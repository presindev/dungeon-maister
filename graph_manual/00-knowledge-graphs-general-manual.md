# Knowledge Graphs for Retrieval: A General Manual

**Instructions for an LLM agent building a knowledge-graph retrieval system.** Read the whole document before writing code. Sections marked **Rule** are constraints on your output.

Version 1.2 · Synthesised from three production designs in unrelated domains and one public reference implementation (`graph-memory-starter`, whose three-table store and seed-then-walk shape underlie Part 19), with every code block executed. The failures documented in Parts 7–9 were found by running the code, not by reasoning about it. Version 1.1 (2026-09-08) added field notes from a full read of that repository and three essays by its authors — *Applying Knowledge Graphs*, *Do you even need a knowledge graph?* and *Your First Knowledge Graph* — marked **[v1.1]** and summarised in Appendix D. Version 1.2 (2026-09-08) is the result of a six-way review — internal coherence, source alignment, code execution, cross-document consistency, fitness as agent input, external citations — whose changes are marked **[v1.2]** and listed in Appendix G. Rules run 1–78; Rules 76–78 are new in v1.2.

---

## 0. How to use this manual

### 0.1 Nothing here is a template

**Rule 1.** No vocabulary, ontology, or example in this manual — or in any reference implementation you have seen — is a starting set. Entity types and predicates are properties of *your* corpus and must be derived from it (Part 3). A borrowed vocabulary models someone else's domain, answers yours badly, and looks plausible enough that nobody notices for months.

Examples below use deliberately abstract names (`policy:threshold_rule`, `role:approver`) precisely so there is nothing to copy. If you catch yourself reaching for a vocabulary you have seen, that is the signal to run the derivation procedure instead.

**[v1.2]** Deriving decides *which* types and predicates exist; once derived, each definition is grounded in a public standard or declared home-grown (§3.4). The two are not in tension. The team behind the most-used graph-retrieval library reached the same conclusion in production: its default extraction prompt models news, not your domain, and they added a step that reads a sample of the corpus and generates the entity types and few-shot examples before indexing (Microsoft Research, *GraphRAG auto-tuning*, September 2024 — Appendix F). Rule 1 is that step done deliberately, with review.

### 0.2 What generalises and what does not

| Layer | Generalises? |
|---|---|
| The two jobs — seeding, then walking | Always, wherever there is a walk (Pattern C has none) |
| Named queries for recurring question shapes, the walk for the rest | Always (§10.3) **[v1.2]** |
| Store shape, provenance, identity register | Always |
| An evidence quote on every prose-extracted fact | Always (Part 12) **[v1.2]** |
| Guards, time filtering, directional discipline | Always, wherever there is a walk |
| Evaluation on identifiers rather than answers | Always |
| **Output contract** — facts, a reading plan, or an aggregate | **Pattern-specific** (Part 2) |
| **Delivery mechanism** — hook, pre-processing step, service | Deployment-specific (Part 11) |
| Store engine | Capacity-specific (§4.1); the schema does not change |
| Vocabulary, aliases, authority ranks, every tunable's value | Never; derive and sweep per project (§14.4) |

### 0.3 The one-paragraph version

Model your domain's *relations* as typed, sourced, guarded edges. When a question arrives, run a deterministic lookup — no model call — that either matches a named query for a recurring question shape (§10.3) or seeds on the entity names the question mentions, walks a bounded number of hops applying guards and time filters, and returns a result whose shape depends on your retrieval pattern. The model then works from what it was given rather than hunting for it. Retrieval accuracy stops depending on model capability.

**Rule 2.** Spend intelligence at build time, answer from structure at query time. Extraction is where a strong model earns its cost, once per document, with nobody waiting. The read path contains no model call. Deterministic code in the read path — a pattern classifier over a slug or type, a scoring multiplier — is structure, not a model call, and is allowed.

### 0.4 Precedence between these documents **[v1.2]**

This manual states the general rules. Four project manuals — `01` (AI Radar, Pattern C), `02` (SharePoint Router, Pattern B), `03` (Director Onboarding, Pattern A), `04` (Upload-to-Chatbot Workbench, Patterns B and A staged, with a review-card gate and a graph visualisation) — restate the subset each project needs **in their own rule numbering** and add the pattern- and deployment-specific contracts that §0.2 says do not generalise. `05-lessons.md` is field evidence from one retrieval redesign (English; the Spanish original is archived). `06-ontology-appendix.md` is a specialised appendix on the ontology — derivation, human versus model drafting, what the model needs, corpus structure as evidence, a pre-extraction linter — and defers to this manual where they might disagree.

When they disagree: (1) On a *general mechanism* — seeding, walking, guards, time, provenance, identity, review gate, permissions, evaluation discipline — **this manual wins** and the project manual is out of date; fix the project manual, do not build the divergence. (2) On a *pattern- or deployment-specific contract* — output shape, metric, fail-closed on authority questions, anchored deadlines, projections, reading budget — **the project manual wins**, because those layers are project-specific by design (§0.2). (3) Where a project manual is *silent*, this manual applies in full. (4) A lesson in `05` never overrides a rule here on its own: reproduce its measurement on your corpus first (Rule 67); if it holds, the rule changes here, then everywhere.

A bare "Rule N" or "Part N" refers to the document it appears in. Cross-references say "Rule N of the general manual".

### 0.5 How an agent should use this manual **[v1.2]**

You are an autonomous agent handed this manual and a corpus, a system, or a request. Work in this order; do not skip a gate on invented input.

1. **Read Appendix A** and answer it in `design-notes.md`. Where an answer is "not yet", that is your next task — not a reason to start on Part 4.
2. **Classify the situation.** (a) Documents and no system: measure Step 0/1 on 20 real questions first (§1.1, §2.1); if no questions exist, run the corpus bootstrap (§3.2) and stop at the proposal. (b) A system that underperforms: classify 30 real failures (§1.3), recording the *rank* of the expected source. (c) "Build me a graph": treat as (a) or (b) — the request names a solution, your job is to re-derive the problem.
3. **Stop-and-ask gates.** Do not proceed past any of these on your own guesses: the competency questions (§3.1 — you never author them); the vocabulary review (Rule 8); source authority ranks (Rule 57 — a closed provisional scale is allowed only if labelled provisional and handed over); named owners per fact family (§1.1); the permission model (Rule 71 — until known, everything is restricted); the pattern (Part 2 — propose with reasons, confirm); anchor-date visibility (Rule 22); corpus locale (Rule 37). Write each open question in `design-notes.md` and ask.
4. **Decide whether to build a graph at all** (Rule 3). If bucket 2 is empty, the deliverable is Step 1: chunking on headings, labels, distilled questions, authority ranking — and its measurement. Say so, and stop.
5. **Name the pattern** at the top of `design-notes.md` (Rule 5).
6. **Follow Part 18** in order. Evals before facts; unresolved endpoints fail the build; do not proceed while red.
7. **Produce every artefact in Appendix E**, in the layout it gives. Extraction output is versioned; the database is not.
8. **Treat every number as a default** (§14.4): expose it, sweep it, sit at the centre of the plateau, re-sweep once the stack is complete, and never sweep against the held-out set.
9. **Report** the mechanism and your own measurements only (Rule 67): before/after on the held-out questions, decoy leakage, seeding hit rate, latency, unresolved endpoints, review and reject backlogs, and the list of gates still open.

**Never:** author the questions; populate from an unreviewed vocabulary; auto-merge entities; let the model traverse or retrieve at query time; blend graph and semantic scores; write retrieved facts as instructions; tell the model to stop searching; overwrite a fact; store secrets or personal dates; log prompt text on a hit; quote someone else's number as your result; commit the database; read the raw table from a consumer.

---

## Table of contents

0. [How to use this manual](#0-how-to-use-this-manual)

1. [Do you need a graph?](#1-do-you-need-a-graph)
2. [Choose the retrieval pattern](#2-choose-the-retrieval-pattern)
3. [Deriving the vocabulary](#3-deriving-the-vocabulary)
4. [The store](#4-the-store)
5. [Identity and resolution](#5-identity-and-resolution)
6. [Time](#6-time)
7. [Seeding](#7-seeding)
8. [Traversal](#8-traversal)
9. [Conditions and parameters](#9-conditions-and-parameters)
10. [The output contract](#10-the-output-contract)
11. [Delivery and failure](#11-delivery-and-failure)
12. [The write path](#12-the-write-path)
13. [Contradiction and precedence](#13-contradiction-and-precedence)
14. [Evaluation](#14-evaluation)
15. [Security and permissions](#15-security-and-permissions)
16. [Maintenance](#16-maintenance)
17. [Anti-patterns](#17-anti-patterns)
18. [Build order](#18-build-order)
19. [Reference kernel](#19-reference-kernel)
20. Appendices — [A Decision worksheet](#appendix-a--decision-worksheet) · [B Glossary](#appendix-b--glossary) · [C Provenance](#appendix-c--provenance-of-this-manual) · [D Field notes](#appendix-d--field-notes-from-external-material-v11) · [E Deliverables](#appendix-e--deliverables-checklist-v12) · [F Further reading and platform notes](#appendix-f--further-reading-and-platform-notes-v12) · [G Change log](#appendix-g--change-log-v12)

---

## 1. Do you need a graph?

Most retrieval problems do not need one. Answer honestly before building.

### 1.1 Where a graph sits on the ladder **[v1.1]**

Retrieval matures in steps, and each step is only worth taking when the previous one has been measured to fail. ("Step" here is the maturity rung; "tier" is reserved for the store engine, §4.1, and "pass" for the two seeding stages, §7.1.)

| Step | What you add | What it buys |
|---|---|---|
| 0 | Files in folders, good names, keyword search, a small index file per folder | Many personal and small-team systems never need to leave this step. Reads grow with the corpus; index files bend the curve. A corpus under about 200,000 tokens can simply be placed in the prompt (Anthropic, 2024 — Appendix F) |
| 1 | A semantic layer over the same files (§2.1) | The question asked *in different words, months later*. Keywords cannot match what was phrased differently |
| 2 | A knowledge graph (this manual) | The document the question gives no reason to open: chains, thresholds, windows, substitution |
| 3 | Ontology and rules with named owners | Regulatory-grade lineage, where every term has a definition someone is accountable for |

Three pieces of evidence keep this honest, all someone else's numbers (Rule 67). Three widely used coding agents run at Step 0 — no vector index, agentic search over files — and one of their creators has said on record that agentic search outperformed retrieval-augmented generation "for the kinds of things people use Code for"; the other two are evidenced only by their tool docs and system prompt. In one independent benchmark (MemoryAgentBench, ICLR 2026; GPT-4o-mini harness, averaged over four competencies) plain keyword search scored 41.5 against 21–28 for four of five graph- or memory-based systems — the fifth, HippoRAG 2, a graph design, tied it at 41.6, and a long-context model beat all of them. And a benchmark built to answer exactly "when do graphs help" (GraphRAG-Bench, ICLR 2026) found plain retrieval equal or better on single-fact questions and graph systems ahead only once several relations had to be bridged, at per-query costs varying forty-fold between graph designs. The direction is consistent: structure earns its place on specific question shapes, not in general, and a graph applied to questions without those shapes costs more and answers no better **[v1.2]**.

The cost of a graph is not compute — it is cheap to run. It is **expensive to be right**. Even at Step 2, every type needs a written definition someone owns (§3.4); Step 3 formalises that ownership with quality rules and named people who decide disputes. A model can do the extraction; it cannot own what is true. Either way the cost is people, up front and forever, and it is the line item most proposals omit. The one graph in this material that lasted did so, its author says, because "we knew the questions up front, and because named people owned the model" — the two preconditions §3.1 and Rule 57 make gates **[v1.2]**.


### 1.2 The test

A graph earns its place when answering requires **chaining relations that share no vocabulary with the question**. The canonical shape: a rule names a role, the role is held by someone, that person is temporarily covered by someone else, and the question mentions none of it. Search cannot reach the last hop, because nothing in the question gives it a reason to look.

Four features mark a graph problem: a **threshold**, a **date or window**, an **override or substitution**, and an **indirection through a role or type**. If your failing questions have none of these, you have a chunking, ranking, or metadata problem — and those are cheaper to fix. A graph applied to them is not neutral: it costs more per query and, on single-fact questions, answers no better (§1.1) **[v1.2]**.

### 1.3 Diagnose against a running system

If something already exists, classify 30 real failures into three buckets. For each, first **record the rank at which the expected source was retrieved** — it is the cheapest way to tell bucket 1 from bucket 2 **[v1.2]**:

1. **Retrieved the right source but ranked or applied it wrong** — buried under look-alike documents, or a threshold, date or authority misapplied. Fixed by authority ranking (Rule 57), typed precedence (Rule 40) and guards on metadata; traversal is not needed, and it does not by itself justify a graph **[v1.2]**.
2. **Failed to retrieve a source that shares no vocabulary with the question.** A graph fixes this, and little else does.
3. **Misunderstood the question, bad chunk boundaries, missing section context.** A graph does **not** fix this.

**Rule 3.** Bucket 2 alone justifies a graph. If it is empty, build metadata, authority ranking, and better chunking instead — far less work. Bucket 3 is usually the largest, and the vocabulary work it forces (aliases, phrasings) is not wasted: it becomes the seeding surface later.

**[v1.2]** Bucket 2 splits by where the missing hop lives: inside the source that *was* retrieved (distil its questions into the index, §2.1) or across sources (the graph). In the one production redesign in this material (`05-lessons.md`), the dominant failure was bucket 1 — the right contract was retrieved in every query and ranked ninth — and authority classes plus a principal-to-satellite precedence rule took first-place precision from 0% to 84% with no traversal at all.

### 1.4 What a graph does not fix

It does not fix contradictory or stale source documents — it **exposes** them, which is valuable but is documentary governance, not retrieval. It does not answer "how does X work" prose questions. And it does not make a small model reason better; it removes retrieval from the set of things the model must do well.

**Rule 4.** If a question cannot be answered by hand from the sources, the graph will not fix it. That is a documentation gap. Report it as such rather than modelling a guess.

---

## 2. Choose the retrieval pattern

The pattern determines the output contract, the store extensions, and the metric. Choosing wrong produces a system that works and answers the wrong questions.

| | **A · Fact injection** | **B · Source routing** | **C · Aggregation** |
|---|---|---|---|
| Question shape | "Who approves X, given Y?" | "What must I read to answer this?" | "What changed? What recurs?" |
| Output | Facts + provenance, into context | A reading plan: which sources, why, in what order | Counts, deltas, trends |
| Who reads the sources | Nobody; the graph holds the facts | The agent, at answer time | Nobody |
| Retrieval | Bounded walk | Bounded walk, then score sources | `GROUP BY`, set difference, time series |
| Metric | Chain completeness by fact id | Source-selection precision and recall | Structural health; per-consumer evals later |
| Corpus fits when | Relations are stable and worth modelling exhaustively | Sources are large, numerous, or authoritative in their own right | Content arrives continuously and is asked about in aggregate |

**Rule 5.** Name the pattern before designing anything, and write it at the top of your design notes. Most confusion in these systems traces to two patterns being built at once without anyone saying so.

**Rule 6.** Patterns compose, but each keeps its own contract. A system may route to sources for depth *and* inject facts for authority questions. What must not happen is a single blended path: route by question shape, and tell the consumer which mode answered.

**Rule 7.** Never blend graph scores with semantic-search scores. Graph nearness and cosine similarity are not on the same scale, and a fused score silently lets a plausible paragraph outrank an exact rule. Fusing *within* semantic search — a keyword leg and an embedding leg over the same chunks, merged by rank — is different and fine.

**[v1.2]** What is forbidden is adding or averaging two *nearness* scores. Structural facts from the graph — authority rank (Rule 57), supersession and amendment status (Rule 40), scope — applied to a search ranking as filters or multipliers are precedence, not fusion, and are how a router applies the graph to search results.

**[v1.2] "GraphRAG" is a fourth job.** What the literature calls GraphRAG (Edge et al., 2024 — Appendix F) is corpus-level sensemaking: an LLM-extracted graph clustered into communities, each pre-summarised, queried by map-reduce over the summaries. It is closer to Pattern C than to fact injection, its indexing cost is dominated by the summaries rather than the edges, and none of its published gains are on the threshold-and-window questions this manual is about. A benchmark result for or against "GraphRAG" says little about a Pattern A or B build until you check which job was measured (Rule 67).

### 2.1 The prose layer

Every real project also has questions the graph should not answer: how something works, why a decision was made. Handle them with semantic search and route (Rule 6). Three techniques that transferred across all three source projects: chunk on the document's own headings rather than fixed windows; carry the source label inside the chunk text so it is embedded and indexed with the content; merge a keyword leg and an embedding leg by rank fusion.

**[v1.1] A fourth technique, and what it measured.** Distil each chunk at write time into the questions it answers, and index those alongside the chunk. This is the semantic-layer twin of Rules 27–28: index content in the shape it will be searched for. Cerebras run their internal engineering knowledge base this way (one "searchable question" per entry as the embedding anchor, 15,000+ questions a day); a personal-corpus replication by the essay's author used two or three questions per note and measured each step with mean reciprocal rank on the same 20 real questions, 17 of them deliberately rephrased:

| Step | MRR | Change |
|---|---|---|
| Naive build: fixed windows, generic embedder | 0.17 | — |
| Cut on headings, label each piece `[file § section]` | 0.30 | +76% |
| Index the distilled questions | 0.43 | +43% |
| Modern small embedder (67 MB, CPU) | 0.52 | +21% (computed) |
| Query rewriting | — | no gain, cut |
| Reranker | — | no gain at this scale, cut |

These are one corpus's numbers, cited as a demonstration under Rule 67; the ladder's *shape* is what transfers, not the deltas (the same author's repository README names the embedder, not the chunking, as "the biggest single lever" — the published ladder says otherwise, which is itself a lesson about reporting) **[v1.2]**. Two lessons transfer. The gain is an accumulation of unglamorous steps, not one trick. And a part that earns its keep at production volume (the reranker) moved nothing at second-brain scale — **measure before adding a component, not only before removing one.** The other side of that finding is on record too: on a mixed corpus Anthropic measured reranking as the largest single step (top-20 retrieval failures 5.7% → 2.9% with contextual hybrid search, → 1.9% with reranking), so treat "no gain" as scale-dependent, not general (Appendix F) **[v1.2]**.

Starting parameters that worked there, to be re-measured on your 20 questions **[v1.2]**: a built-in full-text index for the keyword leg; a small modern embedding model on CPU for the meaning leg — **chosen for the corpus language, not the manual's**: the reference used an English-only model, and a monolingual English embedder on a Spanish corpus is a Step 1 that measures as failed for the wrong reason; reciprocal rank fusion with k = 60 as the zero-tuning default — RRF is sensitive to k, and once a few dozen judged queries exist a single tuned weight on normalised scores beats it (Bruch, Gai and Ingber, ACM TOIS 2023); hits returned with the lines around them; and 20 real questions measured before any tuning. Two independent measurements temper the chunking row: fixed-size splitting at 200–400 tokens without overlap is a strong baseline (Chroma, 2024), and similarity-based "semantic" chunking does not reliably beat it (Qu, Tuo and Bao, 2024). Cutting on headings is a different move — it uses structure the author put there — and the gain above was on one corpus of well-headed notes; on flat prose expect the fixed-size baseline to be hard to beat and the section label to carry more of the improvement than the cut.

**[v1.1] Build details from the reference implementation.** The public `rag/` component of `graph-memory-starter` fixes the numbers: sections cut on headings of level one to three, each capped at about 400 tokens (small sections are not merged), oversized sections split on line groups; the `[file § section]` label prepended to the text that *both* legs index — a minimal, deterministic form of the model-written "contextual header" Anthropic recommends; the embedding model's own query instruction prefixed to the question, because small retrieval models embed passages and queries asymmetrically; in the command-line search, hits returned with six lines of context either side, context lines marked. In a per-prompt hook the top five hits are each truncated to 280 characters and fitted whole into a 1,500-character budget — never half an entry — which sits inside Rule 49's injection budget **[v1.2]**.

The distilled entries carry the same gate as graph facts — **no quote, no entry**: the entry is dropped at build if its verbatim quote is not found in the source, and re-checked on every rebuild. Part 12 has the rule, the column and the difference between *dropping* an index entry and *flagging* a graph fact **[v1.2]**. A cheaper complement to distillation is to give every generated note a machine-facing section — exact names, identifiers, paths, no prose — that the index sees and the human skims past; for Spanish corpora this is also where the canonical, accented, official terms belong beside the colloquial ones used in the body **[v1.2]**. The same move — index a passage under the facts and questions it contains — is one of three retrieval changes that recovered most of the accuracy lost on long histories in the LongMemEval benchmark (ICLR 2025), which also scores *abstention*: a system that answers when it should report a miss loses points, which is §10.2 made measurable (Appendix F) **[v1.2]**.

One nuance the starter's own test cases make visible. Distillation closes the vocabulary gap **within** a document: an out-of-office memo distilled into "who has sign-off while Sarah is away?" now meets that question directly, with no graph. It cannot chain **across** documents: "an £800 refund in March — who signs it off?" still surfaces the £500 rule and stops, because the March delegation lives in another file. Where the hidden hop is inside one source, distil; where it crosses sources, that is the graph's job (Part 1).

Expect the prose layer to carry **more traffic** than the graph in any assistant-shaped product. The graph's value is concentrated in a minority of questions where being wrong is expensive.

---

## 3. Deriving the vocabulary

### 3.1 From questions, when you have them

1. Collect 15–30 real questions in the users' original wording, including the sloppy ones.
2. Answer five by hand, recording every fact used and where it came from.
3. **Note especially the sources you opened that the question gave no reason to open.** Those are what the graph exists for; model the relation that would have led you there.
4. Recurring nouns become entity types; recurring verbs become predicates. Close both lists.
5. Stop when about 90% of the sample is expressible. Log the rest as known gaps.

**[v1.1] This procedure has a name and a source.** It is the *competency questions* method popularised by *Ontology Development 101* (Noy and McGuinness, Stanford, 2001); the term itself is Grüninger and Fox's (TOVE, 1995) **[v1.2]**. The questions are the specification, and the model is written from them before the corpus is extracted. Two consequences worth stating. If you cannot name ten real questions, pause — you may only need search, and search is far cheaper (§1.1). And every later stage is tested against these exact questions, so keep them verbatim and versioned; they are the first eval suite (Part 14). Split them now: about a third held out for the blind test, never tuned against.

**Gate [v1.2].** The agent never authors these questions. Plausible questions written by the builder look real, seed the alias table, and violate Rule 27 invisibly. If none exist, run §3.2 and stop at the proposal.

### 3.2 From the corpus, when you do not

A legitimate first pass for a new domain, producing a **proposal**:

1. **Sample by type, not by volume** — 15–25 sources spanning every type present, including the rare ones. Rare types carry the relations.
2. **Extract candidates with evidence**: frequency, two or three verbatim example sentences, source identifiers. A candidate without evidence is a guess.
3. **Cluster synonyms**, choose one canonical term, keep the rest as aliases — they are the seeding surface you will need.
4. **Look explicitly for source-to-source relations**: which amends which, which supersedes which, which annex belongs to which body. Entity-focused extraction misses these entirely, and in document-heavy corpora they carry most of the routing value.
5. **Flag your own uncertainty**: every predicate you could not evidence twice, every pair of terms that might be one concept.
6. **Emit a vocabulary proposal** with definitions, directions, the core/domain split, aliases, uncertainties, and evidence. Then stop.

**[v1.2]** This is the extract–define–canonicalise loop of Zhang and Soh (EMNLP 2024 — Appendix F): let the model name relations freely on the sample, make it write a definition for each, and only then collapse the definitions onto a closed list. The step that does the work is the *definition*, not the extraction — two predicates with different names and the same definition are one predicate, and that is only visible once both are written down.

**Rule 8.** The bootstrap output is a proposal, not a schema. Do not populate a graph from an uniterated inferred vocabulary. The cost of getting review first is one cycle; the cost of skipping it is re-extracting the corpus.

### 3.3 Two layers, when the corpus spans domains

A **core layer** holds the relations that cross the whole organisation — typical examples, not a starting set (Rule 1): approval, role occupancy, substitution, prerequisite, supersession, amendment, scope — defined once, each with a fixed direction. Each **domain layer** adds five to ten predicates of its own.

Do not build one vocabulary per source folder: the questions that justify a graph are exactly the ones that cross folders, and with independent vocabularies those edges do not resolve — silently. Do not build one flat vocabulary either: forty predicates get applied inconsistently by extraction, and ranking stops distinguishing informative edges from generic ones.

**Rule 9.** A domain may extend the core but never redefine a core predicate with different semantics. If two areas want the same predicate to mean different things, one is modelling wrongly, and discovering that after both are populated is expensive.

**Rule 10.** Keep the total closed and small — ten to twenty predicates for most projects, plus domain extensions. Every predicate needs a written definition and a fixed direction, enforced. Mixed direction makes traversal results depend on data-entry order.
 (A radar keeps it at five to twelve — aggregation punishes width harder than a walk does.)

### 3.4 Ground the definitions; do not borrow the list **[v1.1]**

Rule 1 forbids adopting someone else's vocabulary. It does not forbid grounding your own. Once a type has been derived from your questions, give its definition a source: a published standard where one exists (a person, an organisation, a project, an event, a to-do all have well-defined public meanings), or an explicit *home-grown, because…* where none fits. Cite the standard *in the definition*; do not import its type list, property set or predicate names — that is the borrowing Rule 1 forbids **[v1.2]**. A type without a written definition is not real yet, and the two failure modes are different: a borrowed list models the wrong domain; an ungrounded definition drifts.

Drift is the mechanism to fear. The definitions travel with **every** extraction call, so each chunk is read against the same closed model and a `person` means the same thing on page one and page nine hundred. Leave a definition unwritten and every read invents its own — the front-matter-per-note failure of every unmanaged second brain, where three notes carry three schemas and zero definitions.

**Reify when an edge cannot hold what the fact carries.** A decision has a decider, a date, and possibly a successor that supersedes it; an approval has an approver, a threshold and a window. A two-ended edge has nowhere to put those, so the relation becomes an entity with edges of its own — the W3C *n-ary relations* pattern. The test: does the fact have attributes beyond guard, validity and provenance, or do other facts refer to it? If so, it is a node. Pattern C's `claims` table (Part 4) is this pattern applied wholesale, which is why a radar has claims rather than edges.

Read the resulting types in two classes. **Master data** — people, organisations, roles, projects, policies — changes slowly and is what everything else points at. **Event data** — meetings, decisions, actions, amendments, observations — is dated and resolves *against* the masters, never against itself. Registers before events (Part 5).

---

## 4. The store

Three tables are invariant across every pattern. Everything else is a pattern extension.

```sql
CREATE TABLE entities (
  id TEXT PRIMARY KEY, name TEXT, type TEXT, summary TEXT, source_ref TEXT);
CREATE TABLE aliases (
  entity_id TEXT, alias TEXT, kind TEXT);   -- name|acronym|colloquial|question
CREATE TABLE relations (
  source_id TEXT, target_id TEXT, predicate TEXT,
  guard_json TEXT,                          -- structured conditions (Part 9)
  valid_from TEXT, valid_to TEXT,           -- absolute validity (Part 6)
  weight REAL DEFAULT 1.0,                  -- generic predicates get < 1
  source_ref TEXT,                          -- provenance, never optional
  evidence TEXT);                           -- verbatim source sentence (Part 12); field path for mechanical extraction
```

Columns the rules add when they apply — `entities.merged_into` (Rule 19), `relations.observed_at` (§6.2), `relations.status` (Rule 54) — are omitted above for brevity; add them from the start rather than retrofitting (Rule 20's argument applies to all of them) **[v1.2]**.

**Rule 11.** Every fact carries provenance. It is what lets a user verify before acting, what lets you find the fact to update, and what stops the graph becoming an unfalsifiable oracle. Anchor it to a **stable identifier plus a section anchor** — never a file path or a line number, both of which rot on the first reorganisation or edit. Beside the pointer, store the verbatim sentence the fact was extracted from (`evidence`, Part 12); for mechanical extraction store the field path instead. For transcripts the stable identifier is a timestamp or utterance id, never a line number **[v1.2]**.

**Rule 12.** Aliases get their own table with a `kind`, not a JSON column. This is the extension point for everything later: question phrases, acronyms, embedding-based seeding beside the alias table.

**Rule 13.** Version the extraction output and the schema; treat the database as disposable and rebuildable, and keep it out of version control. You will re-extract repeatedly, and a rebuildable index in git is a merge conflict waiting to happen.

Pattern extensions, added only when the pattern calls for them:

- **Pattern B** adds a `sources` table (stable id, version, supersession, permission group, reading cost) and a `covers` table declaring *what each source is authoritative for*, with a role per link (`defines` / `applies` / `mentions`) — without roles, a long readable guide outranks the instrument it merely summarises.
- **Pattern C** adds `claims` with a review status and an observation timestamp, a `mentions` table with counts, and a `sources` table with authority tier.
- **Any pattern with per-user deadlines** adds anchored milestones (§6.3).

**Rule 14.** Give co-occurrence its own table when it exists at volume ("this page mentions this thing"). It outnumbers typed relations by one or two orders of magnitude, asserts nothing, and its value is the count and the date — which a relation row has nowhere to put. In one table it dominates every ranking.

### 4.1 Store tiers: when to move up **[v1.1]**

The three tables above are engine-independent. Where they live is a capacity decision, not a design one:

| Tier | Engine | Comfortable up to | The walk is |
|---|---|---|---|
| 1 | SQLite (light concurrency) or Postgres (team concurrency, still one relational store) | A few hundred thousand facts | An iterative loop (Part 19) or one recursive query, with the cautions of §8.3 |
| 2 | An embedded graph engine, one file, no server (the Kùzu lineage — archived October 2025; LadybugDB is the maintained fork) | Deep variable-length queries; size ceiling not stated by the source | One line of a graph query language |
| 3 | A server graph database | Team scale and heavy concurrency (this manual's own sizing) | Native, inside the engine |

Move up when store size or concurrent load demands it, **never because chains are deep** — a six-hop chain is six edges at any tier, and Part 8's hop bound applies at all of them. Density, size, vagueness and ambiguity are the axes that hurt, and the schema shape carries across all three. What holds at every tier is Rule 2: code queries the graph; the model reads the result.

---

## 5. Identity and resolution

Deriving an entity id from a normalised name — `uuid5(type + normalised_name)` — gives free cross-source entity resolution with no model, no embeddings, no resolution pass. It is elegant, and its correctness depends entirely on whether **you control the names**.

### 5.1 Internal corpora: enforce the names

**Rule 15.** Use the fullest form of each name as the node and every short form as an alias. Aliases add seeding surface; they do **not** merge nodes. Two spellings become two disconnected nodes and the chain breaks silently at exactly the hop you needed.

**Rule 16.** Fail the build on unresolved edge endpoints. An edge whose source or target name does not resolve is a connection that does not exist. Print it, count it, gate on it — at corpus scale a silent skip is invisible, and it is your earliest warning of a broken chain.

### 5.2 External corpora: detect, never auto-merge

When names arrive from the wild, name-derived identity forks them, and the fork is invisible.

**Rule 17.** Conservative normalisation for **identity**, aggressive normalisation for **detection**. Two detectors that need no model: strip spacing and punctuation entirely and look for exact matches among surviving nodes; and flag entities that appear together on every source and never separately.

**Rule 18.** Detectors produce a review queue, never a merge. Both are heuristics and the second is noisy at low volume. A reported false positive costs a reviewer ten seconds; an auto-applied one fuses two entities forever.

**Rule 19.** Record merges as a `merged_into` pointer rather than deleting nodes, and re-run detection on every ingest. Resolution improves as the corpus grows, so it is not a build step.

### 5.3 The identity register **[v1.1]**

What §5.1 and §5.2 describe is record linkage, and the table it resolves against deserves a name: the **identity register** — one golden record per real-world thing, with every spelling it arrives under as an alias. It is master data management in miniature, and it is built and reviewed *before* event data is ingested, because every event resolves against it and a register error is inherited by every fact downstream. The model and the register set the quality ceiling; no later stage can raise it.

Two additions for corpora derived from speech — transcripts, call notes, recorded meetings. Add a **phonetic blocking key** — a Soundex/Metaphone-class code chosen per language; the English tables mis-key Spanish names — to the detectors of Rule 17: a spoken name written two ways will not collide on punctuation-stripping but will on a phonetic code (the source's examples are "Dan", "Daniel Mercer", "D. Mercer"). And expect a higher rate of partial names ("Dan", "Priya ??") than in written corpora; each is parked for review under Rule 18, never invented, and the parked queue is a build metric.

**[v1.2]** If the parked queue grows beyond what reviewers clear, a model can pre-sort it: LLM matchers reach fine-tuned-model accuracy on record linkage with a handful of examples and, asked to explain each verdict, surface the error patterns a reviewer should look for (Peeters, Steiner and Bizer, EDBT 2025 — Appendix F). The same study found no prompt that works across datasets, which is one more reason the model ranks the queue and a person still decides (Rule 18). Unclustered LLM extraction fragments one entity into several near-synonym nodes at a rate high enough to need this pass (Mo et al., KGGen/MINE, 2025).

---

## 6. Time

Up to three distinct axes. Most projects need two; using one guarantees a rewrite.

### 6.1 Validity — when a fact is true

`valid_from` / `valid_to` on the relation, nulls meaning open.

**Rule 20.** Add both columns from the start, even when both are null. Anything that could ever stop being true — substitutions, contract terms, deprecations, rate changes — needs them, and retrofitting time onto an atemporal graph is a rewrite.

**[v1.2]** The retriever's default `as_of` is today. Pass `None` only when the question is about history, and say so in the output; a retriever that defaults to `None` returns every expired window as current — the §17.1 symptom "yesterday's ruling reads as current", found in this manual's own kernel before v1.2.

### 6.2 Observation — when you learned it

Needed whenever content arrives continuously (Pattern C). `observed_at` is monotonic and never revised, while validity is correctable and can be future-dated. The distinction answers three different questions: what did we learn this quarter, what was in force this quarter, and what did we believe then that turned out wrong.

**Rule 21.** Never overwrite a fact to correct it. Insert the correction with a new observation timestamp and let the original stand with its original source. A graph whose history is editable cannot answer the third question, and that is where it earns institutional trust.

**[v1.2]** This two-axis scheme is bitemporal modelling, and there is a public production implementation to compare against: Graphiti (Zep, 2025 — Appendix F) stamps every edge with when the fact held and when the system learned or retired it, and resolves a contradiction by closing the older edge's validity at the newer edge's start rather than deleting it. Its self-reported accuracy gains are its own (Rule 67; an independent benchmark ranks it below plain keyword search), but the temporal schema is worth copying regardless.

### 6.3 Anchored — relative to the user

Some deadlines are offsets from an event in the *user's own* history: within thirty days of joining, forty-five days before the period closes. The rule is permanently in force; the deadline is personal. Store `anchor` (an event name) plus `offset_days`, plus a tolerance window and a blocking flag, and resolve against session-supplied dates at query time.

**Rule 22.** Anchor dates live in the session, never in the graph. They are personal data and they differ per user; storing them makes the knowledge base single-tenant and turns it into a personnel file.

**Rule 23.** An undeterminable date degrades to a stated question, never an estimate. If the anchor event has not happened, say so and name what is missing.

**Rule 24.** Render absolute computed dates and explicit validity windows, never "currently" or "in two weeks". Retrieved context is often replayed verbatim when a session resumes, and a relative phrase becomes false while a date stays true.

---

## 7. Seeding

Seeding decides whether retrieval fires at all, and **a seeding miss is silent**. This is the single most under-estimated failure in every project reviewed.

### 7.1 Two passes

**Pass 1 — exact phrase match** against names, aliases, and question phrases, longest first, after folding case, accents, and punctuation.

**Pass 2 — token-overlap fallback** when pass 1 finds nothing: seed on aliases where enough content tokens appear in the question, after expanding the tokens of *both* sides into their plural variants.

**Rule 25.** Fold accents and punctuation before matching. Users type without accents, without opening punctuation, in lower case. One line of code, and the difference between a working and a non-working system in any language with diacritics.

**Rule 26.** Apply the same crude normalisation to both sides. A plural drift (`declaración` vs `declaraciones`) silently defeats exact overlap. Two projects in this family learned the same lesson twice: an asymmetric stemmer trimmed one side and not the other, and a symmetric one-character trim turned *declaraciones* into *declaracione* and still missed, because Spanish pluralises consonant-final words with `-es`. Expand each token into a small variant set (`x`, `x` minus `s`, `x` minus `es`) on **both** sides and compare sets — **symmetry matters more than linguistic correctness**. An imperfect transform applied to both sides beats a clever one applied to one. Stopword lists and the minimum content-token length are locale levers (Rule 76): start from a published list for the corpus language and check the miss log for short content tokens the floor removes **[v1.2]**.

### 7.2 The vocabulary gap

**Rule 27.** Build the alias table from users' questions, not from the sources. Sources supply node names; only users supply phrasings. Where users are new to the domain — onboarding, public-facing, cross-department — expect that *most real questions name no entity at all*, and ship at least one question-phrase alias per entity a first-time user could need.

**Rule 28.** Match question phrases before names. They are the most specific evidence of intent: a full phrase identifies the concept more precisely than one of its words appearing anywhere in a sentence.

**Rule 29.** Report which alias fired, in telemetry and optionally in the answer. It tells you what share of traffic arrives through phrasings rather than names — which is whether Rule 27 is working — and it lets the user see their colloquial wording mapped to the domain's term, which is itself onboarding.

**Rule 30.** The miss log is the alias backlog. Log every question producing zero seeds and review weekly — weekly because the first quarter's misses are the real specification, and an alias added a month late has cost a month of silent misses. It is your only visibility into a failure that is otherwise invisible. The miss log is the one place question text is retained (the exception to Rule 51): folded text, zero-seed questions only, a stated retention period and a named reader, kept separate from the invocation log **[v1.2]**.

---

## 8. Traversal

Bounded breadth-first from the seeds, bidirectional, with guards and time filters applied per edge. Three bounds: hops (2–3), edges returned (8–15), and output size. The reason for the numbers: the questions that justify a graph (§1.2) are two or three relations long, a fourth hop is almost always a hub leak (Rules 31–34), and 8–15 edges is what 1,000–3,000 characters holds (Rule 49). They are defaults to sweep (§14.4) **[v1.2]**.

### 8.1 Directional discipline

**Rule 31.** Forward traversal expands freely. Reverse traversal is a **seed-level privilege**: a node discovered by traversing an edge backwards beyond the seed is recorded but neither expands nor contributes to the result.

Reverse traversal earns its place at the seed level, because seeded on a person you want what they are responsible for. Beyond the seed it leaks: a shared role node acts as a hub, and a question about one domain pulls in every other policy that role happens to touch. Two of six evaluation cases failed exactly this way in one project.

**Rule 32.** Gating expansion is not enough — gate **contribution** too. Recording a reverse-reached node while still letting it contribute results leaves the leak in place. It looks fixed and is not. In code this means the *edge* itself is withheld from the returned list, not merely its node from a "contributes" set; a test that checks only the node set does not prove the rule. This manual's own Part 19 kernel passed such a test while returning the leaked edge, until v1.2 **[v1.2]**.

### 8.2 Generic predicates

Every vocabulary has one predicate meaning roughly "is related to", and it will be the most numerous. In one measured corpus it was 54% of all edges and produced 62% of the retrieved noise.

**Rule 33.** Weight predicates by informativeness and rank on nearness divided by weight, so generic edges lose ties to specific ones. Watch the arithmetic: an early implementation divided by weight where nearness was zero at the seed, which does nothing. Use `hop / weight` with hops counted from 1. Assigning weights: core typed predicates 1.0; the "related to" / mentions class at or below 0.5; a predicate carrying more than about a third of all edges is generic by definition (54% in §8.2) **[v1.2]**.

**Rule 34.** Make low-weight predicates **terminal**: they contribute an edge but do not expand the frontier. Weighting only the ranking is insufficient — the frontier still walks into unrelated neighbourhoods through them, and the leak reappears one hop later. This was found by a self-test after Rule 31 was already in place. Read the frontier's edges highest weight first, and never let a terminal edge *claim* a node — otherwise whether a node expands depends on the order rows happen to be stored, and a parallel specific edge read second never expands it **[v1.2]**.

### 8.3 Several seeds, and the single-query walk **[v1.1]**

When a question seeds on two or more entities, the edges worth returning are the ones that **lie on a path between the seeds**; edges that merely hang off one seed are context. Path membership: an edge whose two endpoints were reached from different seeds, or whose node was reached from two or more seeds. Rank by path membership first and nearness second. This is the cheapest cure for top-k crowding — a dense hub entity pushing chain links out of a fixed-size result — and it needs no new data, only the walk recording which seed reached each node. The source proposes it in its limits table and does not implement it; the Part 19 kernel does not either — it records hop, not seed of origin; add a `reached_from` map when a corpus has multi-seed questions **[v1.2]**. The same idea — seed on the entities the question names, then favour nodes that several seeds reach — is what the HippoRAG family implements with Personalised PageRank (Jiménez Gutiérrez et al., ICML 2025), and it is the graph design that most consistently holds its own against plain retrieval in independent evaluations; its margins are on Wikipedia-style corpora (Rule 67) **[v1.2]**.

The walk can also be written as one recursive SQL query instead of the hop loop in Part 19. Two cautions. The published starter's recursive query steps `CASE WHEN source THEN target ELSE source`, which walks both directions freely — that is precisely the hub leak Rules 31–32 exist to stop, and the leak was only found after the loop version was instrumented. And guards, validity windows and terminal predicates need per-edge evaluation, which is awkward to express inside the recursion. If you use a recursive query, carry direction and weight into it or post-filter the result; do not assume the elegance of one query implies the discipline of Part 8.

---

## 9. Conditions and parameters

If conditions live only as prose inside sources, retrieval is blind to them: every variant of a question retrieves the same facts and the model performs the comparison after the fact. Sometimes correctly.

Put conditions on the **edge**, as structured data, so branches are separable:

```json
{"predicate": "escalates_to",  "guard": {"amount_gt": 500,  "currency": "EUR"}}
{"predicate": "handled_by",    "guard": {"amount_lte": 500, "currency": "EUR"}}
```

| Status | Condition | Action |
|---|---|---|
| pass | Every key satisfied | Follow |
| fail | Any key contradicted | **Do not follow** — structural suppression of the wrong branch |
| unresolved | A parameter was not extractable | Follow, and **flag** |

**Rule 35.** Unresolved keeps all branches and flags them. Dropping loses the answer; silently picking one invents a precondition the user never stated. The flag tells the consumer to ask. Two amounts in one question are also unresolved: an extractor that silently returns the first has picked a branch **[v1.2]**.

**Rule 36.** Numeric and date guards are permissive under a missing parameter, but **scope guards are restrictive**: an unstated region, tenant, or entity means the default, so a scope-specific edge is out of scope rather than unresolved. Without this asymmetry, every question retrieves every jurisdiction's version of the rule.

### 9.1 Parameter extraction

**Rule 37.** Extract numeric parameters from the **raw** string, before any normalisation that touches punctuation, and handle the locale's separators explicitly. **Gate [v1.2]:** the locale (decimal mark, thousands separator, date order) is an input from the user, not a default inherited from this manual's es-ES examples.

This is not a detail. In one implementation, folding punctuation (correct, for Rule 25) ran before amount extraction (also correct in isolation). `40.000` became `40 000`, the parser captured `000`, the amount became zero, and the system confidently authorised something eight times over its threshold. Worse, a second test case *passed* while carrying the same corrupted amount — **right for the wrong reason**, which is how this bug class survives review.

**Rule 38.** Unit-test the parameter extractor as a standalone function, on locale-specific inputs, separately from any retrieval test. A retrieval test can pass with a corrupted parameter; only a unit test catches it. Cover: thousands separators in both conventions, decimal marks, symbol before and after the number, a bare year that must **not** parse as money, an amount followed by an unrelated number (`€ 500 2026` must not become 5,002,026 — all three reference extractors in this family failed it before v1.2), two amounts in one sentence (unresolved, Rule 35), the wrong-locale case (`$1,200.50` parsed with the decimal-comma convention is a 1000× error), and both date orders where dates are extracted **[v1.2]**.

---

## 10. The output contract

### 10.1 By pattern

**Pattern A — facts.** Numbered facts, each with provenance and any flags, plus a scope line echoing the extracted parameters so a misparse is visible rather than silently wrong. Optionally a derived conclusion, kept in its own function, off by default, and never shipped without the facts it rests on. Abstract shape **[v1.2]**:

```
graph: 3 facts · 2 ms · amount 40,000 EUR · seeded by question phrase «puedo firmar» → Signature delegation
  1. Signature delegation --[requires approval of]--> Centre manager        (RGF-2021 §4.2) [amount > 15,000 EUR]
  2. Centre manager --[held by]--> <person>                                 (ORG-2026 §1)
  3. <person> --[covered by]--> <person>  valid 2026-08-01 … 2026-08-31     (DEL-2026 §3)
```

Order matters inside the contract: models retrieve worst from the middle of a long context (Liu et al., TACL 2024 — Appendix F), so the chain — including the hop the question never named — goes first, guards and provenance beside it, context edges last, and the whole result short enough that there is no middle to lose.

**Pattern B — a reading plan.** Source identifiers with a stated reason (which entity, at what hop), ordered, budgeted against a reading cost, with superseded versions dropped and permissions applied.

**Rule 39.** In Pattern B the router never answers and never summarises. If source *content* appears in the plan, you have rebuilt Pattern A and discarded the reason for having the sources.

**Rule 40.** Model amendment separately from supersession. A superseded source is dead: never route to it. An amending source is alive and partial — it modifies rather than replaces, and a correct answer usually needs both. Attach in-force amendments to their principal, ordered principal first, and never let an amendment outrank the instrument it modifies. Give amendments validity windows, or every amendment ever issued is attached forever.

**Pattern C — aggregates.** Counts, deltas, and trends over a parameterised period grain, from a view that excludes unreviewed content. One projection per consumer, read-only, each owning its own rendering and budget.

**Rule 41.** Projections may not write back — not a score, not a ranking, not a cached summary. The moment one does, a single consumer's interpretation becomes every consumer's fact.

### 10.2 The miss is part of the contract

**Rule 42.** Render the miss explicitly — a **loud miss**. Silence is ambiguous: the consumer cannot distinguish "no graph installed" from "graph consulted, holds nothing", and under the second reading it should fall back rather than infer. The cost is a handful of tokens on unrelated turns.

**Rule 43.** Offer near-miss candidates by token overlap on a total miss — a route forward, and vocabulary the user learns. Never an answer.

**Rule 44.** Where being wrong is expensive, name who to ask and state that the system does not know. "Not recorded here; this is handled by X" is worth more than an apology, and far more than a plausible paragraph. This is the fail-closed half of the contract; Rule 47 is the fail-open half, and Rule 50 says where the boundary runs **[v1.2]**.

**Rule 45.** Write retrieved facts as declarative statements about the world, never as instructions. Imperative, out-of-band-sounding text can trip prompt-injection defences, at which point the text is surfaced to the user instead of used, and retrieval silently stops working. The one defensible exception is a short factual instruction not to infer, on a miss, in high-stakes domains. Use it verbatim rather than improvising: `graph: 0 facts · not covered here. Nearest topics: A; B. Handled by <unit>. Do not infer.` **[v1.2]**

### 10.3 Named queries before the walk **[v1.1]**

Once the competency questions exist, a handful of shapes recur — *who owns what*, *what was decided about X*, *facts as of a date*, *which sources amend this one*. Write each as a **named, parameterised query** run directly against the store: exact, complete, and trivially testable. Route the question to a named query when its shape matches (Rule 6), and reserve the bounded walk for the open-ended remainder. Shape matching is deterministic — a `question`-kind alias or a pattern over the folded text names the query; if nothing matches, fall through to seeding. The model never picks the query **[v1.2]**. This is the same discipline as Pattern C's projections applied inside Patterns A and B, and it usually covers the majority of traffic with the smallest, most auditable code. In a document router the query "principal instrument plus its in-force satellites" *is* the typed routing that moved a real corpus most (`05-lessons.md`, lesson 5).

---

## 11. Delivery and failure

Where retrieval runs depends on deployment: a prompt-submission hook in an agent framework, a pre-processing step before the model call, or a service the orchestrator calls. The contract is what matters, and it is the same in all three.

**Rule 46.** Graph retrieval runs **before** the model is invoked, not as a tool the model may call during reasoning. Tool-calling retrieval reintroduces the judgement this design removes: the model decides when it has enough, and that judgement scales with model capability, context length, and effort settings. This rule governs the graph and any facts delivered by push. The prose layer (§2.1) may run in the same hook or be exposed as a tool; the cold-start note below says how to choose. The consumer's own search tools stay available regardless (Rule 50) **[v1.2]**.

**[v1.1] Pull versus push.** The shortest way to say Rule 46: in a *pull* design the model hunts for facts during the turn — search, read, search again — and cost and accuracy both depend on the model. In a *push* design code finds the facts first and hands them over; there is one model call, the cost is fixed, and accuracy comes from structure. Most "graph" demonstrations are still pull designs with a graph as decoration.

Measured on the public three-file trap case (one question, one corpus, six runs — a demonstration under Rule 67, with the per-model figures in Appendix D): the pull arm's cost grew with corpus size and the smallest model stopped at the first fact and named the wrong approver; the push arm injected a fixed ~400 tokens in 2 ms with zero tool calls, and every model tier answered correctly. One caveat the source's own inputs reveal **[v1.2]**: the two arms were not built from the same documents — the search arm ran over twelve raw files seeded with decoys, the graph was extracted from eight hand-modelled files with no decoys — so the figures conflate "graph versus search" with "modelled versus raw corpus" (§14.3). The economic consequence still stands: **a strong model builds the graph once; a cheap model can answer what the graph covers**, because correctness has moved upstream into the structure — and coverage is always partial (Rule 50).

**Rule 47.** Fail open. Any failure — unparseable input, missing store, malformed data, an exception in traversal — yields no retrieval and a normal turn. An empty result is **not** a failure: it is a miss and is rendered under Rule 42. Wrap the body in a broad exception handler that logs and exits cleanly. This is the one place where catching bare `Exception` is correct: the alternative is a stack trace where the user's turn should be. Fail open is about *infrastructure* and *unrelated turns*: the user's turn proceeds. It does not decide what the model may do with a loud miss on a high-stakes question — that is Rule 50's scoped exception. Check the store exists before connecting: the reference graph hook has no handler, and a SQLite connect on a missing path silently creates an empty database as a side-effect of the failed read **[v1.2]**.

**Rule 48.** Never destroy or block the user's input because retrieval failed. No lookup failure justifies it.

**Rule 49.** Budget explicitly, inside your own code rather than relying on the platform: under 50 ms wall clock for the graph walk, 1,000–3,000 characters injected, 5–15 facts. Anything else the same hook runs (a keyword or semantic leg, §2.1) gets its own stated budget, and the sum is what the user waits for on every turn. Check your delivery mechanism's output ceiling — Claude Code documents that tool results above roughly 30,000 characters are replaced by a file path plus a preview, and the same wrapper has been observed on hook output above about 10 KB (Appendix F); keep injections well under 10 KB, which the budget above does **[v1.2]**.

**[v1.1] The cold-start cost of a semantic leg in a hook.** A prompt hook is a fresh process each time. The reference semantic layer measured about 0.9 s per prompt with the embedding model loading on every call, under 0.1 s keyword-only, against 2 ms for the graph walk. Three ways to keep the hook fast: keep the embedding model in a warm process the hook calls; run only the keyword leg in the hook (measure it — "under 0.1 s" is already twice Rule 49's graph budget) and leave the full two-leg search as a tool for prose questions (permitted by Rule 46 as scoped); or fire the semantic leg only on a graph miss. **Default: graph walk plus keyword leg in the hook, two-leg search as a tool.** Change it only with a measurement, and never ship a hook that adds a second to every turn **[v1.2]**.

**[v1.2] Hooks are processes; on Windows three things break silently.** Console encoding (force UTF-8 on stdout and stderr before printing `§`, `→` or `€`); hook JSON payloads carrying unescaped path backslashes (repair before parsing); and relative command paths that depend on the working directory (use the harness's project-directory variable). Verify each with the store deleted and with a path containing spaces (Part 18). The exact Claude Code envelope and the verified event payloads are in Appendix F.

**Rule 50.** Never gate the consumer's own search tools because a graph exists. Coverage of a hand-modelled graph is always partial, and instructing a model to stop searching converts every coverage gap into a hallucination. Scope any authority claim to the facts actually retrieved. The exception is scoped and structural, not a prompt **[v1.2]**: in a domain where being wrong is expensive (Rule 44), questions *routed to the graph by shape* (Rule 6) — who approves, who signs, up to what amount — are answered from the graph or reported as a loud miss with the factual do-not-infer line Rule 45 permits; the prose layer is not offered as a substitute for that answer. This is "fail closed" in the glossary. It never gates the model's tools on prose questions, and it never applies to a graph that was not consulted.

**Rule 51.** Log every invocation: hit or miss, seeds, the alias kind that fired, result identifiers, elapsed time. Log identifiers and counts, **not** prompt text — retrieval runs on every question, so verbose logging quietly creates a transcript of everything users typed. The one exception is the miss log (Rule 30): zero-seed questions are retained as folded text because the alias backlog needs the wording — state the retention period and who may read it, and keep it separate from the invocation log **[v1.2]**.

---

## 12. The write path

Capture is cheap and constant; comprehension is expensive and deferred. Reads never invoke a model; writes never block a user.

**Rule 52.** Spend your best model on extraction. It is the one place where model capability converts directly into retrieval quality, and it runs once per source, offline.

**Rule 53.** Constrain extraction to the closed vocabulary with a short prompt, and require that every edge endpoint appears in the extracted node list. Endpoints that do not resolve are Rule 16's canary. State the contract in lines the model cannot misread **[v1.2]**: only the closed vocabulary; only facts *stated* in the source, never inferred or reconciled with other sources; the fullest name as node, short forms as aliases; every endpoint present in the node list; properties (dates, amounts) read off the page — an extractor that infers a due date has invented a fact with provenance.

**[v1.2] An abstract extraction prompt.** Derived from the reference starter's prompt with its two contradicted lines removed (its fixed five types — Rule 1 — and "put conditions in the description" — Part 9):

```
You extract facts from ONE source into a closed vocabulary. Output JSON only.
Source id: {source_id}. Section anchors available: {anchors}.
ENTITY TYPES (closed) — {type}: {one-line definition; source of definition} …
PREDICATES (closed, directed) — {predicate}: {subject type} → {object type}; {definition} …
RULES
1. Use the fullest name as `name`; every short form goes in `aliases`.
2. Every edge endpoint must appear in `nodes`. Anything you cannot name goes to `rejects`, never to `edges`.
3. Any type or predicate not listed above goes to `rejects` with the sentence.
4. Every edge carries `evidence`: a verbatim sentence from the source, at most 200 characters. No quote, no edge.
5. Conditions go in `guard` as structured keys ({amount_gt, amount_lte, currency, scope, …}), never in prose.
6. Dates that bound when a fact is true go in `valid_from` / `valid_to` (ISO). Unknown = null.
7. Extract only what the source states. Do not infer, complete, or reconcile with other sources.
OUTPUT {"source_id","nodes":[{"name","type","summary","anchor"}],
        "edges":[{"source","predicate","target","guard","valid_from","valid_to","evidence","anchor"}],
        "aliases":[{"entity","alias","kind"}],
        "rejects":[{"kind":"type|predicate|entity","text","sentence"}]}
```

Extraction output is one file per source at `extraction/<source_id>.json`, keys sorted, committed to version control, carrying `source_hash`, `extracted_at`, `model` and `prompt_version`; the build refuses to load a file whose `source_hash` no longer matches the source, which turns Rule 74 into a diff. The built database is gitignored (Rule 13). Measure extraction the way the MINE benchmark does (Mo et al., 2025 — Appendix F): plant known facts in a handful of sources, run the build, and count how many survive as retrievable edges.

**[v1.1] Front matter as a declared vocabulary per document.** Where the sources are files you control, let each carry a small header declaring its type, the entities it is authoritative for, and the documents it links to (the reference corpus does this; its build does not read the header — that use is this manual's extension **[v1.2]**). Extraction of those fields is mechanical, so it may be auto-approved under Rule 55, and it gives the build a stable skeleton that prose extraction only has to fill in. Front matter is a maintenance discipline, not a prerequisite: extraction from unstructured prose works, but the vocabulary is the prerequisite either way.

**[v1.1] A reference write path, as imperatives.** The `digest/` component of the public starter turns each closed assistant session into a note the index can find; its design points transfer to any automated ingestion (what the starter itself does is described in Appendix D):

- **Filter capture in code, not by a model.** Only the user's words and the replies survive; tool calls, results, file dumps and reasoning are dropped before any model reads the text, so nothing is judged out by mistake.
- **Set a minimum-turns threshold** below which a session is not memory, and tell the writing prompt to say when a session was thin — a thin session written up as complete is worse than no entry.
- **Capture on every event that ends a context** — session end *and* context compaction — and stamp each staged file with session id plus time, because one long session closes twice and neither half may overwrite the other **[v1.2]**.
- **Stage to disk and defer**: hand the write-up to the next session as a background task or run it detached; the user never waits. The log is append-only.
- **Keep failures retryable**: a failed write-up leaves the staged input in place and logs the reason; configuration falls back to code defaults so a corrupt config file cannot stop capture **[v1.2]**.
- **Hash each note** so re-*distillation* is idempotent — unchanged notes are skipped — and read the corpus location from the index the write path feeds (a `meta` row), never from a second config, so the two cannot disagree **[v1.2]**.
- **Run the comprehension child in an empty directory** with the parent's session markers stripped, so it fires none of the parent's hooks and is never itself captured.
- **Let a note reach the index even when its distillation fails** — a dropped distil still leaves a searchable note **[v1.2]**.

**[v1.1] Quote-grounding as a build gate.** The reference index drops any distilled entry whose verbatim quote is not found in its source, and re-checks on every rebuild. The same gate belongs on the graph: **require a verbatim quote as evidence on every prose-extracted fact, and re-verify it against the source on every rebuild.** The `evidence` column on `relations` (Part 4) holds the sentence the edge was extracted from; a prose-extracted edge the model cannot evidence does not enter the graph, and a mechanically extracted one records the field it came from instead. On rebuild, a graph fact whose quote is gone is *flagged* (Rule 74), where a distilled index entry is *dropped* — the graph keeps history, the index does not **[v1.2]**. Three things follow at no extra cost. The evidence becomes mechanical even when the edge is not: the model still chooses the predicate, but it cannot invent the sentence — which does **not** move quoted prose facts under Rule 55's auto-approval (a true quote under a wrong predicate is still a wrong fact) but removes fact-checking from the reviewer's job, so review time goes to judgement **[v1.2]**. Rule 74's staleness report becomes a query: a fact whose quote no longer appears in its source is flagged automatically. And a reviewer sees the sentence beside the edge, which turns a ten-second check into a two-second one. The evidence quote is for review, staleness checks and audit; it is **not** injected into context by default — retrieved facts are rendered as declaratives (Rule 45), and a verbatim policy sentence is exactly the instruction-shaped text Rule 69 screens for. Rule 69's loader applies to `summary`, not to `evidence` **[v1.2]**.

**[v1.1] The reject log is the write path's miss log.** Rule 53 constrains extraction to the closed vocabulary; say what happens to the rest. Anything off-list — an unknown predicate, an unknown type, an entity the register cannot resolve — goes to a **reject log**, never to the database, with the chunk and the sentence it came from. The rule of the whole write path fits in one line: *AI proposes; code decides what is written.* Review the reject log the way Rule 30 reviews the miss log: a predicate rejected fifty times is a vocabulary gap, a name parked fifty times is a register gap, and both are found here before any user meets them. Run ingestion as a batch rebuild first; continuous per-source ingestion is the later option, once the batch is proven and the reject rate is known.

**Rule 54.** Where ingestion is automated, put the review gate in the **schema**: a status column defaulting to unreviewed, and a view filtering to approved that every consumer reads. No consumer query may reference the raw table — treat a bare read of it as a defect, the way you would treat a missing permission check.

**Rule 55.** Auto-approve only mechanical extraction whose failure is benign, or content from a system of record you already trust. Judgement-bearing extraction from prose stays queued; a model's confidence score is not a review. A verbatim evidence quote (above) is not a review either; it is what makes the review short **[v1.2]**.

**Rule 56.** One source of truth. Where a pipeline runs sources → intermediate artefact → graph, only the first link is authoritative and the rest are generated in CI. If any stage can be edited independently, they diverge within weeks and the system becomes a confident liar with citations.

---

## 13. Contradiction and precedence

Any corpus above a certain size contains sources that contradict each other. The graph should record that they did.

**Rule 57.** Rank source authority at ingestion — one integer per source on a **closed, small scale** (three to five levels), obvious to whoever knows the corpus. Without it, precedence resolves by an arbitrary proxy: recency, similarity, or insertion order, each wrong sometimes in a way nobody notices. Nobody outside the organisation can supply this ranking. **Gate [v1.2]:** until the organisation supplies it, a deterministic pattern classifier (core / supporting / peripheral by document type and slug) may stand in — labelled *provisional*, handed over for confirmation, and never a free-text field: a model-generated open `doc_type` produced 150+ near-duplicate values in one corpus and was unusable as a key (`05-lessons.md`, lesson 9).

**Rule 58.** Resolve by written policy in one place — authority first, recency second, confidence last and only as a tiebreak — never by an implicit `ORDER BY` scattered through consumers.

**Rule 59.** Surface the losing side. Colleagues may be following the lower-ranked source, so the user needs to know it exists and disagrees. And a system that shows the conflict is auditable, while one that resolves it invisibly is asking to be trusted on precisely the question where it should show its work.

**Rule 60.** Detect contradictions in CI, not at read time, and report them to whoever owns the sources. Finding that a practical guide contradicts a current instrument is real value delivered beyond answering the question.

---

## 14. Evaluation

**Rule 61.** Assert on identifiers — fact ids, source ids — never on answer text. This isolates retrieval from model variance and turns each failure into a precise diagnostic rather than "something is wrong".

**Rule 62.** Every case names both what must be **present** (the full chain, including the hop the wording never hints at) and what must be **absent** (the decoys). The absent half is the more valuable one: it is the only thing proving suppression works, and it catches the regression where a widened alias list starts dragging in a neighbour.

**Rule 63.** Plant decoys deliberately: a superseded version, another scope's variant of the same rule, an inapplicable threshold tier, a name collision. A graph tested only on clean data measures nothing, because production data is never clean.

**[v1.1] Keep a blind test.** The source asks the original competency questions back once the build is done; this manual splits them **[v1.2]**: one set you tune against, one **held-out** set (about a third of the 15–30, a workable default) the build is never adjusted to pass, asked back only when a stage is declared done. Every held-out case is scored the way Rule 61 scores everything else — the answering fact id and its evidence quote (Part 12) must be present in the retrieved set — and the score is the honest state of the build, whatever the demonstration felt like. Tuning against the questions you report on is the overfit §14.3 and §14.4 guard against; the blind test is its structural remedy: the number it produces is the specification for what to fix next, not a result to publish.

### 14.1 Case shapes

| Shape | Asserts |
|---|---|
| The chain | The full multi-hop path, including the non-obvious hop |
| Threshold above / below | Two values return **different** results, each excluding the other |
| Window in / out | Same question, two dates, two correct answers |
| Scope collision | Another region's or tenant's variant is excluded |
| Superseded | The archived version is never returned |
| Cross-domain leak | A question in one domain pulls nothing from another via a shared hub |
| Vocabulary gap | A colloquial, conjugated, or unaccented phrasing seeds correctly |
| Parameter parsing | The extractor as a **unit** test on locale inputs |
| Out of scope | An unrelated question returns nothing, explicitly |
| Permission | A restricted source is absent for a user without access |
| Amendment attached / expired absent **[v1.2]** | The in-force amendment travels with its principal; an expired one does not (Rule 40) |
| Depth and fan-out **[v1.2]** | One case per hop count up to the bound, one alias-only seed, one deliberate miss — a suite where every case is a 3-hop chain never notices that 1-hop fan-out or alias seeding broke |

Every case has a non-empty absent set: at least one decoy of the shape the case tests **[v1.2]**.

### 14.2 Metrics and gates

Chain completeness (100% on the trap suite), decoy leakage (zero), chain share of the output (the ratio of on-path results to total — measured at 3/8 in one unweighted corpus), seeding hit rate, latency, and unresolved endpoints at build (zero, enforced).

**Rule 64.** For source routing, protect **recall** over precision. A missing source produces a confident wrong answer; an extra one costs tokens. Treat any recall failure as build-breaking while tolerating moderate precision.

**Rule 65.** Structural health checks stand in where there are no consumer questions yet: entity-resolution collisions, orphan rate, predicate concentration, contradictions, review backlog. Keep them after real evals arrive — health checks catch rot, retrieval evals catch wrong answers.

**Rule 66.** Wire evals into CI on every change to the graph or the retriever. The graph is code, a fact edit that breaks a chain is a production bug, and it is invisible in code review.

### 14.3 Comparing against a baseline honestly

Run the without-graph arm **before** wiring the graph in, or in an isolated copy the retriever cannot reach. Pin the same model on both sides with reasoning effort fixed, or you are measuring effort settings. Run each cell several times — the weak-model, no-graph cell is the noisy one, and reporting its worst run as typical is what gets these demonstrations dismissed.

**[v1.1] Tactics that make the comparison hold up.** Two from the starter's graph A/B: give the no-graph corpus its own repository root so a project-scoped retrieval hook cannot reach it by accident; and pin the same model and disable extended thinking on both sides where the model allows it — on models where thinking cannot be turned off, pin the same effort level instead **[v1.2]** — so a reasoning budget is not what you are measuring. One from the same author's semantic-layer measurement **[v1.2]**: **rephrase most of the evaluation questions deliberately** — 17 of 20 there — so the suite measures robustness to wording rather than recall of the phrasing the author had in mind; then keep the harness running as a permanent regression gate rather than a one-off report.

**[v1.2] Both arms must be built from the same documents.** In the published A/B the search arm ran over twelve raw documents seeded with decoys while the graph was extracted from eight hand-modelled documents with front matter and no decoys. The result still demonstrates the mechanism, but it also measures curation. Extract the graph from the raw folder, decoys included, or the comparison flatters the graph (Rules 63, 67). And be wary of results reported only as LLM-judged pairwise win rates — several graph-retrieval papers are evaluated that way, and a later systematic comparison showed the judge's verdict shifts with the order the two answers are presented (Appendix F). Assert on identifiers (Rule 61) and you do not have that problem.

**Rule 67.** Report the mechanism, not the numbers. Figures from someone else's corpus — token counts, latencies, accuracy deltas — are demonstrations, not benchmarks. Reproduce them on yours before repeating them to anyone.

### 14.4 Tuning discipline **[v1.2]**

Every number in this manual and in the kernel — hops, edge cap, fuzzy threshold, generic weight, token length floor, output budget, chunk size, RRF k — is a **default, not a constant**. Defaults here worked on the corpora they were measured on and nowhere else. The three rules below come from the one production redesign in this material (`05-lessons.md`, lessons 10, 13, 14b, 14c), where they were worth three points of first-place precision after everything else was done.

**Rule 76.** Expose every lever as configuration (an environment variable or one config file), with a default that is a no-op where the lever does not apply and reversible without a rebuild. This is what makes an honest A/B (`X=off` vs `X=on`) and a production rollback possible.

**Rule 77.** Sweep each lever against the tuning set and leave the default at the **centre of its plateau**, never at the first value that passes. A default on the edge of its plateau gives away metric and breaks on the next corpus. Where two corpora are available, a change that helps one and is a no-op on the other is trustworthy; one that helps only one is suspect.

**Rule 78.** Re-sweep one factor at a time **after** the whole stack is assembled, before freezing defaults. Optima move when other levers change; a final one-factor-at-a-time pass costs minutes. Report the swept values and the held-out score together (Rule 67); never sweep against the held-out set (Part 14).

---

## 15. Security and permissions

**Rule 68.** The extraction output is executable-adjacent: anyone who can edit it can place text into the model's context on every question, invisibly. Review it like code.

**Rule 69.** Sanitise free-text fields at load. Summaries and descriptions reach the model verbatim, and content derived from sources can carry instruction-shaped text. Reject imperative framing at the loader rather than trusting the writer.

**Rule 70.** Never store secrets. Retrieved context lands in transcripts on disk and is replayed on resume. Store the *location* of a secret, never its value.

**[v1.2] Retrieved text is an attack surface, not only a leak surface.** Instructions hidden in a source the system pulls into context are followed as if the user wrote them (Greshake et al., 2023), and a handful of planted passages in a large corpus can steer answers to targeted questions with high reliability (PoisonedRAG, USENIX Security 2025; OWASP LLM01/LLM08, 2025 — Appendix F). Two properties of this design limit the exposure and should be kept for that reason: the read path contains no model call (Rule 2), so nothing retrieved is interpreted as an instruction before it reaches the consumer; and every fact carries provenance to a governed source (Rule 11) and an evidence quote (Part 12), so an injected edge has to survive the write-path gates and a reviewer, not a similarity search. The indexer must also exclude its own artefacts — staged captures, logs, state files, the built database — and anything credential-shaped, or the write path feeds the model its own pending sessions and secrets on the next prompt; keep one exclusion list shared by the indexer and the repository ignore file.

**Rule 71.** Filter by permission inside the retrieval query, not afterwards. Pointing at an unreadable source leaks its existence and title and produces a confusing downstream failure.

**Rule 72.** Watch the aggregation leak: an entity summary synthesised across several sources will leak restricted content to users who may see only some of them. Either derive summaries at the lowest sensitivity level, or partition the store by sensitivity and query the partition the user may see. This is the least obvious hole in the whole design.

**Rule 73.** Normalise result counts where their variation is itself disclosure. A header reading "8 facts" for one user and "3" for another reveals that restricted material exists.

---

## 16. Maintenance

A wrong fact is worse than no graph: it is served authoritatively, with a citation, on every relevant question, and it defeats the model's own scepticism.

In order of value: provenance on every fact; validity windows so time-bound facts expire instead of lying; generation in CI from a single source of truth; ownership per fact family; a staleness report (sources changed since extraction, windows elapsed, citations pointing at sections that no longer exist); and supersession rather than deletion, so you retain the audit trail of what the system said last quarter and why.

**Rule 74.** Facts whose source no longer contains them must be flagged, not silently kept. A citation pointing at moved or deleted content is the most common form of graph rot.

**Rule 75.** Reconcile against the source system on a schedule. Sources get moved, archived, and replaced without anyone telling the graph.

---

## 17. Anti-patterns

**Design and scope**
- Building a graph for a problem whose failures are all chunking and ranking (Part 1).
- Adopting a vocabulary from an example instead of deriving one (Rule 1).
- Designing retrieval before any consumer or question set exists (§3.1).
- Moving to a heavier store because chains are deep (§4.1) **[v1.2]**.
- Building two patterns at once without naming either (Rule 5).
- One vocabulary per folder, or one flat vocabulary across all domains (§3.3).

**Modelling**
- Collapsing a role and its holder into one node (§1.2, §3.4): every personnel change becomes a rewrite and substitution becomes inexpressible.
- Conditions as prose on a corpus with overlapping rules (Part 9).
- One time column (Part 6).
- An open predicate vocabulary; generic predicates at full weight (Rules 10, 33).
- Modelling co-occurrence as a typed relation (Rule 14).
- Conflating amendment with supersession (Rule 40).

**Implementation**
- Parsing numbers after folding punctuation (Rule 37).
- Asymmetric normalisation between alias and question (Rule 26).
- Reverse traversal without discipline; gating expansion but not contribution (Rules 31–32).
- Ranking arithmetic that does nothing at the seed (Rule 33).
- A model call inside the retrieval path (Rule 2).
- Graph retrieval as a tool the model may call (Rule 46).
- A recursive walk that steps both directions freely (§8.3) **[v1.2]**.
- A retriever whose default date is "no date" (§6.1) **[v1.2]**.

**Output and delivery**
- Silent misses (Rule 42).
- Instructing the model to stop searching (Rule 50).
- Putting source content in a routing plan (Rule 39).
- Injecting a derived conclusion without its evidence (§10.1).
- Imperative phrasing in retrieved facts (Rule 45).

**Process**
- Testing retrieval but not the parameter parser (Rule 38).
- Asserting on answer text (Rule 61).
- Testing only on clean data (Rule 63).
- Auto-committing extracted facts; consumers reading the unreviewed table (Rules 54–55).
- Editing generated artefacts independently of their source (Rule 56).
- Versioning the built database (Rule 13).
- Quoting someone else's benchmark as your result (Rule 67).
- Prose facts without an evidence quote; tuning against the questions you report on (Part 12, Part 14) **[v1.2]**.
- Adding a retrieval component without measuring it first; a default left at the first value that passed (§2.1, §14.4) **[v1.2]**.
- Comparing a curated graph arm against a raw search arm (§14.3) **[v1.2]**.

### 17.1 Symptom to stage **[v1.1]**

Every modelling and retrieval failure above traces to one stage of the build, which is the point of building in stages: a wrong answer tells you which part to fix. Read the table from the symptom. Then classify the fix by kind — an extension of the same design, a tuning of it, a capacity move, or modelling discipline — before spending on it **[v1.2]**.

| Symptom | Owning stage | What was skipped |
|---|---|---|
| Whole classes of question are unanswerable; facts have no home | Model (Part 3) | The competency questions, or a type that should have been reified |
| "Who was in the room" comes back wrong; one person, three records | Identity (Part 5) | The register, or the detectors were auto-merging instead of parking |
| Answers pass as complete with stated facts missing | Extraction (Part 12) | A partial read of the source, or definitions not travelling with the call |
| "Says who?" cannot be answered; a wrong answer cannot be traced | Provenance (Rule 11) | The source pointer, or the evidence quote |
| Yesterday's ruling reads as current; the past answers | Temporal (Part 6) | Validity windows, or supersession modelled as deletion |
| The right fact exists and is not found | Seeding (Part 7) | Aliases from real questions; folding; the miss log |
| Unrelated material arrives through a shared node | Traversal (Part 8) | Directional discipline; terminal predicates |
| Two variants of a question return the same facts | Conditions (Part 9) | Guards on the edge; the parameter unit test |
| The model answered when the graph held nothing | Output (Part 10) | The loud miss |
| Two sources disagree and the answer picked one silently | Precedence (Part 13) | Authority rank; surfacing the losing side |

---

## 18. Build order

0. **Measure the current step on 20 real questions** (§1.1) — mean reciprocal rank or precision at k, on identifiers. If Step 0/1 has not been built and measured, build and measure it first (§2.1); a Step 1 that passes is the deliverable **[v1.2]**.
1. **Decide whether you need a graph** (Part 1). If bucket 2 is empty (Rule 3), stop and fix chunking, metadata, and authority ranking.
2. **Name the pattern** (Part 2), confirm it with the owner, and write it at the top of the design notes.
3. **Collect the competency questions** (§3.1) — 15–30, verbatim, versioned, never authored by you — or run the corpus bootstrap and get the vocabulary proposal reviewed (§3.2, Rule 8). Split the questions now: about a third held out for the blind test (Part 14).
4. **Fix the vocabulary**: entity types and predicates with directions and grounded definitions (§3.4), core/domain split, reified relations where an edge cannot hold the fact.
5. **Rank source authority** on a closed scale and record stable identifiers (Rule 57); a provisional classifier is labelled as such.
6. **Set up generation**: sources → artefacts → graph, rebuilt in CI, database gitignored (Rules 13, 56); store at Tier 1 unless size or concurrency says otherwise (§4.1). Batch rebuild first; continuous per-source ingestion only once the batch is proven — reject rate known and stable across two rebuilds **[v1.1]**.
7. **Write the evals first**, including decoys, a non-empty absent set per case, and the parameter unit tests (Rule 38). They will fail; that is the point — and the reason is vocabulary validation: a predicate for which no plausible question can be written does not earn its place.
8. **Run the no-graph baseline now**, on the same questions, with the model and effort pinned (§14.3). There is no graph to leak yet, so this is the clean arm; record it **[v1.2]**.
9. **Build and review the identity register** (§5.3): master entities and their aliases first, detectors producing a review queue, never a merge (Rules 17–19). Events resolve against it **[v1.2]**.
10. **Model a small slice** — 10–30 entities — with guards, validity and evidence quotes from the start.
11. **Build**, with the reject log on (Part 12); fix every unresolved endpoint (Rule 16) and read the reject log before proceeding.
12. **Implement seeding** with folding and both passes; unit-test the parameter extractor separately.
13. **Write the named queries** for the recurring shapes (§10.3); then **implement the walk** with directional discipline and predicate weighting; then the pattern's output contract **[v1.2]**.
14. **Run the tuning evals.** Expect vocabulary bugs, not code bugs. Do not proceed while red. Ask the held-out set once, when this stage is declared done; its score is the spec for the next fix.
15. **Wire delivery** with fail-open; verify with malformed input, with the store deleted, and on Windows with a path containing spaces.
16. **Measure the with-graph arm** against the baseline from step 8; if the baseline must be re-run, run it in an isolated copy the retriever cannot reach (§14.3). Record both; they are your before-and-after.
17. **Sweep every lever** (§14.4): expose it, find the plateau, sit at its centre, re-sweep once the stack is complete **[v1.2]**.
18. **CI the evals and health checks**; start the miss log and the reject-log review (Rules 30, 51).
19. **Ship narrow with stated scope**, then grow from the miss log rather than from imagination. Produce every artefact in Appendix E.

---

## 19. Reference kernel

The parts that were invariant across every project: folding, locale-aware parameter extraction, two-pass seeding with symmetric plural variants, guarded directional traversal with predicate weighting, and near-miss candidates. Entity names are deliberately abstract. Self-tests cover guard branching, temporal windows, hub leakage (asserted on the returned edges, not only the node set), row-order independence of terminal edges, unresolved guards, Spanish `-es` plurals, and the parser — all passing. Not here: the output contract (Part 10), multi-seed path ranking (§8.3), the evidence re-verification (Part 12), `merged_into` (Rule 19). Every constant at the top is a default to sweep (§14.4) **[v1.2]**.

```python
"""Retrieval kernel: the parts that were invariant across every project shape.

Entity names here are deliberately abstract (`policy:threshold_rule`,
`role:approver`) so that nothing in this file suggests a domain to imitate.
Replace them with a vocabulary derived from your corpus.

What is here: folding, locale-aware parameter extraction, two-pass seeding,
a guarded directional walk, and an explicit miss. What is not here: the output
contract, which is pattern-specific. Every constant below is a DEFAULT to be
exposed as configuration and swept per corpus (Rules 76-78).
"""
from __future__ import annotations

import json
import re
import sqlite3
import time
import unicodedata

SCHEMA = """
CREATE TABLE entities (
  id TEXT PRIMARY KEY, name TEXT, type TEXT, summary TEXT, source_ref TEXT);
CREATE TABLE aliases (
  entity_id TEXT, alias TEXT, kind TEXT);   -- name|acronym|colloquial|question
CREATE TABLE relations (
  source_id TEXT, target_id TEXT, predicate TEXT,
  guard_json TEXT,                          -- {"amount_gt":500,"currency":"EUR"}
  valid_from TEXT, valid_to TEXT,           -- absolute validity
  weight REAL DEFAULT 1.0,                  -- generic predicates get < 1
  source_ref TEXT,                          -- provenance, never optional
  evidence TEXT);                           -- verbatim source sentence (Part 12)
CREATE INDEX idx_rel_src ON relations(source_id);
CREATE INDEX idx_rel_tgt ON relations(target_id);
"""

def _variants(token: str) -> set:
    """Expand a token into the forms it might match; applied to BOTH sides.

    Correctness matters far less than SYMMETRY: both the alias and the question
    pass through this, so an imperfect rule that is applied identically to both
    sides still matches. Spanish pluralises consonant-final words with '-es'
    (declaracion -> declaraciones) and vowel-final ones with '-s'; trimming a
    single 's' turns 'declaraciones' into 'declaracione' and still misses.
    Expanding both sides into a variant set handles both.
    """
    out = {token}
    if len(token) > 3 and token.endswith("s"):
        out.add(token[:-1])
    if len(token) > 4 and token.endswith("es"):
        out.add(token[:-2])
    return out


# Locale levers (Rule 76): derive the stopword list and the minimum content-token
# length from the corpus language; check the miss log for what the floor removes.
STOP = {"a", "al", "de", "del", "el", "en", "es", "la", "las", "lo", "los", "me",
        "mi", "para", "por", "que", "se", "si", "su", "un", "una", "y", "the",
        "of", "to", "for", "is", "and", "who", "what", "when", "can", "i"}
MIN_TOKEN = 3          # content tokens shorter than this are ignored in pass 2
SYMBOLS = {"£": "GBP", "$": "USD", "€": "EUR"}
ALIAS_ORDER = {"question": 0, "acronym": 1, "name": 2, "colloquial": 3}


# --------------------------------------------------------------------------- #
# Text folding — for MATCHING ONLY. Never parse numbers from folded text.
# --------------------------------------------------------------------------- #
def fold(text: str) -> str:
    text = unicodedata.normalize("NFKD", text.lower())
    text = "".join(c for c in text if not unicodedata.combining(c))
    return " ".join(re.sub(r"[^\w\s]", " ", text).split())


# --------------------------------------------------------------------------- #
# Parameter extraction — from the RAW string, locale-aware
# --------------------------------------------------------------------------- #
def extract_amount(question: str, decimal_comma: bool = True):
    """Parse money before any punctuation folding destroys the separators.

    decimal_comma=True  -> es-ES/de-DE: '.' groups thousands, ',' is decimal
    decimal_comma=False -> en-US/en-GB: ',' groups thousands, '.' is decimal
    """
    q = question.lower()
    # Digits may be grouped by '.', ',' or a single space, but never by a run of
    # whitespace: "€ 500 2026" is an amount followed by a year, not 5,002,026.
    num = r"\d+(?:[.,]\d+)*(?: \d{3}(?!\d))*(?:[.,]\d+)?"
    m = (re.search(rf"([£$€])\s*({num})", q)
         or re.search(rf"({num})\s*([£$€])", q)
         or re.search(rf"({num})\s*(eur\b|euros?\b|usd\b|dollars?\b|gbp\b|pounds?\b)", q))
    if not m:
        return None, None
    if m.group(1) in SYMBOLS:
        currency, raw = SYMBOLS[m.group(1)], m.group(2)
    elif m.group(2) in SYMBOLS:
        currency, raw = SYMBOLS[m.group(2)], m.group(1)
    else:
        raw, word = m.group(1), m.group(2)
        currency = ("EUR" if word.startswith("eur") else
                    "USD" if word.startswith(("usd", "dollar")) else "GBP")
    raw = re.sub(r"\s", "", raw).rstrip(".,")
    if decimal_comma:
        raw = raw.replace(".", "").replace(",", ".") if "," in raw else \
            (raw.replace(".", "") if re.fullmatch(r"\d{1,3}(\.\d{3})+", raw) else raw)
    else:
        raw = raw.replace(",", "")
    try:
        value = float(raw)
    except ValueError:
        return None, None
    return (value, currency) if value > 0 else (None, None)


# --------------------------------------------------------------------------- #
# Seeding — two passes, because users conjugate and abbreviate
# --------------------------------------------------------------------------- #
def seed(db, question: str, fuzzy_threshold: float = 0.6):
    """fuzzy_threshold: a majority of content tokens; below half, near-misses
    (Rule 43) are the honest output. A default to sweep (Rule 77)."""
    q = " " + fold(question) + " "
    q_variants = {v for t in q.split() for v in _variants(t)}
    rows = db.execute("""SELECT entity_id, alias, kind FROM aliases
                         UNION ALL SELECT id, name, 'name' FROM entities""").fetchall()
    rows.sort(key=lambda r: (ALIAS_ORDER.get(r[2], 9), -len(r[1])))

    hits, trace = [], []
    for eid, alias, kind in rows:                       # pass 1: exact phrase
        if f" {fold(alias)} " in q and eid not in hits:
            hits.append(eid)
            trace.append((kind, alias, "exact"))
    if hits:
        return hits, trace
    for eid, alias, kind in rows:                       # pass 2: token overlap
        tokens = [t for t in fold(alias).split()
                  if t not in STOP and len(t) > MIN_TOKEN]
        if not tokens:
            continue
        overlap = sum(1 for t in tokens if _variants(t) & q_variants)
        if overlap / len(tokens) >= fuzzy_threshold and eid not in hits:
            hits.append(eid)
            trace.append((kind, alias, "fuzzy"))
    return hits, trace


def near_misses(db, question: str, limit: int = 3):
    """Candidates offered on a total miss. Never an answer."""
    tokens = {t for t in fold(question).split() if t not in STOP and len(t) > MIN_TOKEN}
    if not tokens:
        return []
    best = {}
    for name, label in db.execute("""SELECT e.name, a.alias FROM aliases a
                                     JOIN entities e ON e.id = a.entity_id
                                     UNION ALL SELECT name, name FROM entities"""):
        overlap = tokens & set(fold(label).split())
        if overlap:
            score = len(overlap) / len(tokens)
            if score > best.get(name, 0):
                best[name] = score
    return sorted(best.items(), key=lambda kv: -kv[1])[:limit]


# --------------------------------------------------------------------------- #
# Guards and validity
# --------------------------------------------------------------------------- #
def guard_status(guard_json, params) -> str:
    """'pass' | 'fail' | 'unresolved'. Unresolved is kept and flagged."""
    if not guard_json:
        return "pass"
    status = "pass"
    for key, expected in json.loads(guard_json).items():
        if key in ("amount_gt", "amount_lte"):
            got = params.get("amount")
            if got is None:
                status = "unresolved"
            elif key == "amount_gt" and not got > expected:
                return "fail"
            elif key == "amount_lte" and not got <= expected:
                return "fail"
        elif key == "currency":
            got = params.get("currency")
            if got is None:
                status = "unresolved"
            elif got != expected:
                return "fail"
        elif key == "scope":
            # Scope guards are RESTRICTIVE: an unstated scope means the default,
            # so a scope-specific edge is out of scope rather than unresolved.
            if params.get("scope") != expected:
                return "fail"
        else:
            status = "unresolved"
    return status


def active_at(valid_from, valid_to, as_of) -> bool:
    """as_of=None means 'history': every window passes. retrieve() defaults to today."""
    if as_of is None or (not valid_from and not valid_to):
        return True
    return (not valid_from or as_of >= valid_from) and (not valid_to or as_of <= valid_to)


# --------------------------------------------------------------------------- #
# Walk — guarded, time-filtered, with directional discipline
# --------------------------------------------------------------------------- #
GENERIC_WEIGHT = 0.5   # at or below this, an edge is terminal (default to sweep)


def walk(db, seeds, params, hops=3, max_edges=12):
    """Returns (edges, contributing_nodes).

    Directional discipline: forward traversal expands freely; reverse traversal
    is a seed-level privilege. A node discovered by traversing an edge backwards
    beyond the seed is recorded but neither expands nor contributes, because
    'what else connects to this hub' is a different question from the one asked.
    Rule 32: the EDGE that reached it is withheld from the result, not only the
    node from `contributes` — a test on the node set alone proves nothing.
    """
    reached = dict.fromkeys(seeds, 0)
    contributes = set(seeds)
    frontier, edges, seen = list(seeds), [], set()

    for hop in range(hops):
        if not frontier:
            break
        marks = ",".join("?" * len(frontier))
        # ORDER BY weight DESC: a specific edge is read before a generic one to
        # the same node, so whether the node expands never depends on row order.
        rows = db.execute(f"""
            SELECT rowid, source_id, target_id, predicate, guard_json,
                   valid_from, valid_to, weight, source_ref
            FROM relations
            WHERE source_id IN ({marks}) OR target_id IN ({marks})
            ORDER BY weight DESC, rowid""",  # noqa: S608
                          (*frontier, *frontier)).fetchall()
        nxt = []
        for rid, s, t, p, g, vf, vt, w, ref in rows:
            status = guard_status(g, params)
            if status == "fail" or not active_at(vf, vt, params.get("as_of")):
                continue
            terminal = w <= GENERIC_WEIGHT
            forward = s in frontier
            reverse = (not forward) and t in frontier
            if reverse and hop > 0:
                # Reverse beyond the seed: recorded, never expanded, never
                # returned (Rules 31-32).
                reached.setdefault(s, hop + 1)
                continue
            if rid not in seen:
                seen.add(rid)
                edges.append({"s": s, "p": p, "t": t, "weight": w, "ref": ref,
                              "guard": status, "hop": hop + 1,
                              "window": (vf, vt) if (vf or vt) else None})
            # A generic, low-weight predicate is TERMINAL: it contributes an
            # edge but does not propagate, and it does not CLAIM the node - a
            # specific edge to the same node may still expand it (Rule 34).
            if forward and t not in reached:
                if not terminal:
                    reached[t] = hop + 1
                    contributes.add(t)
                    nxt.append(t)
            if reverse and s not in reached:                 # hop == 0 here
                if not terminal:
                    reached[s] = hop + 1
                    contributes.add(s)
                    nxt.append(s)
        frontier = nxt

    # Rank by nearness divided by predicate weight, so generic predicates lose
    # ties to specific ones. Without this, the most numerous predicate wins.
    # `hop` is already counted from 1 in the edge record (Rule 33).
    edges.sort(key=lambda e: e["hop"] / max(e["weight"], 0.01))
    return edges[:max_edges], contributes


def name_of(db, eid):
    row = db.execute("SELECT name FROM entities WHERE id=?", (eid,)).fetchone()
    return row[0] if row else eid


def retrieve(db, question, as_of="today", scope=None, hops=3, max_edges=12):
    """as_of defaults to today; pass None only for a question about history,
    and say so in the output. None would return every expired window as current."""
    t0 = time.perf_counter()
    if as_of == "today":
        as_of = time.strftime("%Y-%m-%d")
    amount, currency = extract_amount(question)
    params = {"amount": amount, "currency": currency, "as_of": as_of, "scope": scope}
    seeds, trace = seed(db, question)
    if not seeds:
        return {"seeds": [], "edges": [], "params": params, "trace": [],
                "candidates": near_misses(db, question),
                "ms": (time.perf_counter() - t0) * 1000}
    edges, contributes = walk(db, seeds, params, hops, max_edges)
    return {"seeds": seeds, "edges": edges, "contributes": contributes,
            "params": params, "trace": trace, "candidates": [],
            "ms": (time.perf_counter() - t0) * 1000}


# --------------------------------------------------------------------------- #
# Self-test on an abstract graph. Replace with your own vocabulary.
# --------------------------------------------------------------------------- #
def _demo_db():
    db = sqlite3.connect(":memory:")
    db.executescript(SCHEMA)
    ents = [("policy:threshold_rule", "Threshold rule", "POLICY"),
            ("role:approver", "Approver role", "ROLE"),
            ("role:local_approver", "Local approver role", "ROLE"),
            ("person:holder_a", "Holder A", "PERSON"),
            ("person:cover_b", "Cover B", "PERSON"),
            ("policy:unrelated_rule", "Unrelated rule", "POLICY")]
    for i, n, t in ents:
        db.execute("INSERT INTO entities VALUES (?,?,?,?,?)", (i, n, t, "", "doc:base"))
    rels = [
        ("policy:threshold_rule", "role:approver", "escalates_to",
         '{"amount_gt":500,"currency":"EUR"}', None, None, 1.0, "doc:rule#s2"),
        ("policy:threshold_rule", "role:local_approver", "handled_by",
         '{"amount_lte":500,"currency":"EUR"}', None, None, 1.0, "doc:rule#s1"),
        ("role:approver", "person:holder_a", "held_by", None, None, None, 1.0, "doc:roster"),
        ("person:holder_a", "person:cover_b", "covered_by", None,
         "2026-03-01", "2026-03-31", 1.0, "doc:cover#s4"),
        # Hub leak probe: an unrelated policy sharing the local approver role.
        ("policy:unrelated_rule", "role:local_approver", "handled_by",
         None, None, None, 1.0, "doc:other"),
        ("policy:threshold_rule", "policy:unrelated_rule", "mentions",
         None, None, None, 0.1, "doc:index"),
    ]
    for r in rels:
        db.execute("INSERT INTO relations VALUES (?,?,?,?,?,?,?,?,NULL)", r)
    for e, a, k in [("policy:threshold_rule", "threshold rule", "name"),
                    ("policy:threshold_rule", "quien lo aprueba", "question"),
                    ("policy:threshold_rule", "declaracion de bienes", "question"),
                    ("person:holder_a", "holder a", "name")]:
        db.execute("INSERT INTO aliases VALUES (?,?,?)", (e, a, k))
    db.commit()
    return db


def _order_db(generic_first: bool):
    """Two parallel edges seed->x (generic 0.1 and specific 1.0), then x->y.
    Whether y is reached must not depend on which edge is stored first."""
    db = sqlite3.connect(":memory:")
    db.executescript(SCHEMA)
    for i in ("s", "x", "y"):
        db.execute("INSERT INTO entities VALUES (?,?,?,?,?)", (i, i, "T", "", "doc"))
    gen = ("s", "x", "mentions", None, None, None, 0.1, "doc", None)
    spe = ("s", "x", "governs", None, None, None, 1.0, "doc", None)
    for r in ((gen, spe) if generic_first else (spe, gen)):
        db.execute("INSERT INTO relations VALUES (?,?,?,?,?,?,?,?,?)", r)
    db.execute("INSERT INTO relations VALUES (?,?,?,?,?,?,?,?,?)",
               ("x", "y", "governs", None, None, None, 1.0, "doc", None))
    db.commit()
    return db


def _test():
    ok = True

    def check(label, got, want):
        nonlocal ok
        good = got == want
        ok = ok and good
        print(f"  {'PASS' if good else 'FAIL'}  {label}: {got!r}"
              + ("" if good else f"  (expected {want!r})"))

    print("parameter extraction (es-ES):")
    for text, want in [("un contrato de 40.000 euros", 40000.0),
                       ("1.250,50 €", 1250.5), ("€ 15.000", 15000.0),
                       ("900 euros", 900.0), ("el año 2026 fue duro", None),
                       ("€ 500 2026", 500.0), ("1 200 €", 1200.0)]:
        check(text, extract_amount(text)[0], want)
    print("parameter extraction (en-US):")
    check("$40,000", extract_amount("a $40,000 contract", decimal_comma=False)[0], 40000.0)

    db = _demo_db()
    print("\nguard branching:")
    hi = retrieve(db, "Threshold rule: quien lo aprueba, 800 euros")
    lo = retrieve(db, "Threshold rule: quien lo aprueba, 200 euros")
    check("above threshold escalates", any(e["t"] == "role:approver" for e in hi["edges"]), True)
    check("above threshold hides local branch",
          any(e["s"] == "policy:threshold_rule" and e["t"] == "role:local_approver"
              for e in hi["edges"]), False)
    check("below threshold takes local branch",
          any(e["s"] == "policy:threshold_rule" and e["t"] == "role:local_approver"
              for e in lo["edges"]), True)

    print("\ntemporal window:")
    march = retrieve(db, "Threshold rule 800 euros", as_of="2026-03-15")
    june = retrieve(db, "Threshold rule 800 euros", as_of="2026-06-15")
    check("cover active in window", any(e["p"] == "covered_by" for e in march["edges"]), True)
    check("cover absent outside", any(e["p"] == "covered_by" for e in june["edges"]), False)
    check("default as_of is today, not history",
          retrieve(db, "Threshold rule 800 euros")["params"]["as_of"] is not None, True)

    print("\ndirectional discipline (hub leak):")
    check("unrelated policy does not contribute",
          "policy:unrelated_rule" in lo.get("contributes", set()), False)
    check("hub-leak edge absent from RETURNED edges (Rule 32)",
          any(e["s"] == "policy:unrelated_rule" for e in lo["edges"]), False)
    check("terminal 'mentions' edge still returned once (Rule 34)",
          sum(1 for e in lo["edges"] if e["p"] == "mentions"), 1)

    print("\nterminal edges do not depend on row order (Rule 34):")
    for gf in (True, False):
        odb = _order_db(generic_first=gf)
        edges, contrib = walk(odb, ["s"], {"amount": None, "currency": None,
                                           "as_of": None, "scope": None})
        check(f"y reached when generic edge stored {'first' if gf else 'second'}",
              "y" in contrib, True)

    print("\nunresolved guard:")
    none_amt = retrieve(db, "Threshold rule: quien lo aprueba")
    check("both branches kept",
          len({e["t"] for e in none_amt["edges"]
               if e["s"] == "policy:threshold_rule"}
              & {"role:approver", "role:local_approver"}), 2)
    check("flagged unresolved",
          any(e["guard"] == "unresolved" for e in none_amt["edges"]), True)

    print("\nseeding and miss:")
    check("fuzzy pass fires", bool(retrieve(db, "cual es el threshold rules aqui")["seeds"]), True)
    check("Spanish -es plural fires (declaraciones vs declaracion)",
          bool(retrieve(db, "que declaraciones de bienes tengo que presentar")["seeds"]), True)
    miss = retrieve(db, "completely unrelated question about logistics")
    check("miss returns no edges", miss["edges"], [])

    print("\n" + ("ALL PASS" if ok else "FAILURES ABOVE"))
    return 0 if ok else 1


if __name__ == "__main__":
    import sys
    sys.exit(_test())
```

```bash
python3 kernel.py     # runs the self-tests
```

The output contract (Part 10) is not in the kernel, because it is the one layer that does not generalise. Build it per pattern.

---

## 20. Appendices

### Appendix A — Decision worksheet

Answer before writing code. If any answer is "not yet", that is the next task, not a reason to start building.

0. Which step of the ladder (§1.1) are we on today, and what **measured** failure of that step justifies the next? Which metric, on which 20 questions? **[v1.2]**
1. Which of the three buckets (§1.3) do our failures fall into? How many of each? At what rank was the expected source retrieved?
2. Do our questions involve thresholds, windows, overrides, or role indirection?
3. Which pattern (Part 2)? Is a prose layer also needed, and how do we route?
4. Who supplies the vocabulary — real questions, or a reviewed corpus bootstrap?
5. Does the corpus span domains needing a core/domain split?
6. Which time axes do we need? Are any deadlines user-relative?
7. Do we control entity names, or do they arrive from outside?
8. Who ranks source authority, and by when?
9. Where does retrieval run, and what is its budget?
10. Are there permissions? Do summaries aggregate across sensitivity levels?
11. Is ingestion automated? Where is the review gate?
12. What are our ten eval cases, and which decoys do they exclude?
13. How many competency questions do we have verbatim, who supplied them, and which third is held out? **[v1.2]**
14. Is the identity register built and reviewed before any event source is ingested? **[v1.2]**
15. Does every prose-extracted fact carry an evidence quote, and who reads the reject log? **[v1.2]**
16. Which store tier, and what measurement would move us up? **[v1.2]**
17. Where does the prose layer run — hook or tool — and what is its budget? **[v1.2]**
18. What is the corpus locale, and which embedder matches its language? **[v1.2]**

### Appendix B — Glossary

**Seeding** — matching question text to graph entry nodes; job one of two.
**Walking** — collecting what connects to the seeds, hop by hop; job two.
**Guard** — structured applicability conditions on an edge, evaluated by the retriever rather than the model.
**Decoy** — a fact matching the question's keywords that does not apply.
**Directional discipline** — forward traversal expands; reverse traversal is a seed-level privilege.
**Terminal predicate** — a low-weight, generic edge that contributes a result but does not expand the frontier.
**Validity time / observation time / anchored deadline** — the three time axes (Part 6).
**Loud miss** — an explicit "nothing found", so absence is unambiguous (Rule 42).
**Miss log** — the retained folded text of zero-seed questions; the alias backlog (Rule 30).
**Hub leak** — unrelated material reached through a shared node such as a role; what Rules 31–34 prevent.
**Prose layer / semantic leg** — the prose layer is the job (questions the graph should not answer, §2.1); the semantic leg is the embedding half of its hybrid search.
**Review gate** — status column plus a filtered view; structural, not procedural.
**Projection** — a consumer-specific, read-only derivation.
**Precedence policy** — the written order resolving contradictions between sources.
**Fail open** — a retrieval failure yielding a normal turn.
**Fail closed** — returning nothing rather than something plausible, on high-stakes questions routed to the graph by shape (Rule 50's scoped exception).
**Step / pass / tier** **[v1.2]** — step: rung on the maturity ladder (§1.1); pass: seeding stage (§7.1); tier: store engine (§4.1) or source authority level (Pattern C).
**Master data / event data** **[v1.2]** — slow-changing things everything points at, versus dated records that resolve against them (§3.4).
**Parked / review queue** **[v1.2]** — a candidate merge or unknown name held for a person to decide; never applied automatically (Rules 18, §5.3).
**Golden record** **[v1.2]** — the one register entry per real-world thing that every mention resolves to.
**Satellite document** **[v1.2]** — an amendment, annex, side letter or exhibit that modifies a principal instrument without replacing it (Rule 40); routed after its principal, never instead of it.
**Trap case / trap suite** **[v1.2]** — an eval whose correct answer requires the hop the wording never hints at, surrounded by decoys.
**Named query** **[v1.2]** — a parameterised query for one recurring competency-question shape, run against the store instead of the walk; routed to deterministically, never chosen by the model (§10.3).
**Pull / push retrieval** **[v1.1]** — pull: the model searches during the turn; push: code retrieves before the turn and hands the model the result. The graph is always push; the prose layer may be either (Part 11).
**Store tier** **[v1.1]** — the engine the three tables live in: relational, embedded graph, or server graph. A capacity choice; the schema and the two jobs do not change.
**Question distillation** **[v1.1]** — at write time, deriving the questions a chunk answers and indexing those; the semantic-layer twin of question-phrase aliases.
**Evidence quote** **[v1.1]** — the verbatim sentence a fact was extracted from, stored beside it and re-verified against the source on every rebuild. No quote, no fact.
**Competency questions** **[v1.1]** — the real questions the graph must answer, written before the model; the specification and the first eval suite (term: Grüninger and Fox, 1995; popularised by *Ontology Development 101*, 2001).
**Identity register** **[v1.1]** — the `entities` and `aliases` tables plus `merged_into` pointers (Rule 19), read as one register of golden records that every mention resolves against; built before event data, reviewed by people.
**Reification** **[v1.1]** — promoting a relation to an entity when it carries attributes an edge cannot hold (the n-ary relations pattern).
**Reject log** **[v1.1]** — where off-list predicates, unknown types and unresolved names go instead of the database; the write path's miss log.
**Blind test** **[v1.1]** — held-out competency questions the build is never tuned against, scored on identifiers plus evidence (Rule 61).

### Appendix C — Provenance of this manual

Synthesised from three production designs in unrelated domains, plus a public reference implementation. Derived from the MIT-licensed `graph-memory-starter` (Glitch Cat Club; read at commit 496a6e9 as recorded on 2026-09-08): the three-table store, name-derived entity ids, the seed-then-walk shape, hook delivery, and — in v1.1 — the no-quote-no-entry evidence gate and the deferred write path. Guards on edges, directional discipline, terminal predicates, two-pass folded seeding, the review gate and every output contract are this family's own; Appendix D lists the divergences. The delivery-contract details were verified against the Claude Code reference at `code.claude.com/docs` on 2026-09-08 (Appendix F) and are versioned — re-verify before shipping.

Every code block was executed. Rules 26, 32, 33, 34, and 37 exist because the corresponding code failed its own tests first — and in v1.2 the kernel was found to violate Rule 32 while passing a self-test that asserted on the wrong set, which is now the sentence appended to that rule. Assume your corpus contains equivalents and write the tests that would catch them.

### Appendix D — Field notes from external material **[v1.1]**

Three essays and the full `graph-memory-starter` repository were read against this manual on 2026-09-08. The repository's core was already the skeleton of Part 19 in v1.0 (Appendix C); what v1.1 adds is the material in its `rag/` and `digest/` components and in the essays. What was adopted is marked **[v1.1]** in the body; this appendix records what was adopted, what was deliberately not, and where to look. Note that the essays use "Tier" for two different ladders (maturity in one, store engine in another); this manual keeps them apart as *step* and *tier*.

**Adopted from the essays.** The maturity ladder and the "expensive to be right" cost framing (§1.1). Question distillation at write time and the measured semantic-layer ladder, including the two components that measured as useless at small scale (§2.1). Store tiers and the rule that depth is never the reason to move up (§4.1). Path-membership ranking for multi-seed questions — proposed in the source's limits table, not implemented in its code (§8.3). The pull/push framing and the fixed-cost, model-independence argument (Part 11). Front matter as a declared vocabulary per document — its use as a mechanically extracted, auto-approvable skeleton is this manual's extension (Part 12). Isolation and thinking-off as A/B tactics (§14.3); deliberate rephrasing comes from the same author's separate semantic-layer measurement, not from the graph A/B. From *Your First Knowledge Graph* — a seven-step method piece (questions, model, register, digest, proof) worked on 76 dated meeting transcripts with five types in its diagram (six in its definitions table, which adds *organisation*) and five verbs, with a companion video ("How a Knowledge Graph Made Haiku as Accurate as Fable 5", Glitch Cat Club): the name of the questions-first procedure (§3.1); grounding definitions in public standards, reification, and the master/event split (§3.4); the identity register, the phonetic blocking key and the parked queue (§5.3); named queries before the walk (§10.3); the reject log and "AI proposes, code decides" (Part 12); the blind test — the source asks the original questions back; the tune/held-out split and "a third" are this manual's (Part 14); the symptom-to-stage map (§17.1); batch before continuous (Part 18). The page is also the clearest statement of why unmanaged second brains fail: YAML front matter with no governing definition drifts note by note, and a `[[link]]` is a hope until something checks that it resolves.

**Adopted from the repository.** The semantic-layer build numbers and the query-instruction detail (§2.1); the no-quote-no-entry gate and its extension to an `evidence` column with automatic staleness (Part 12); the within-document versus across-document boundary for distillation (§2.1); the cold-start cost of an embedding model in a hook (Part 11); the write-path design points (Part 12). The starter's `digest/` captures on session end and pre-compaction, stages the filtered text to disk, hands it to a background sub-agent or a detached headless process, appends to a daily log, distils the log into questions, and rebuilds the index; its `.gitignore` excludes the built databases, pending captures, state files and credential-shaped files.

**Contrasted, and kept as this manual has it.** The starter stores conditions in entity *descriptions* and lets the model apply them; Part 9 puts them on the edge as guards, because two overlapping rules on one entity cannot be told apart in prose, and Rule 37's locale bug is what happens on the way there. Its single recursive query walks both directions without distinction — §8.3 says why this manual does not; the leak is visible in the README's own headline case, where four of the eight returned facts belong to unrelated policies. Its build prints unresolved edge endpoints and exits 0 (a misspelled endpoint in the chain silently names the wrong person), and drops unresolved aliases with no message, where Rule 16 gates. A shared entity keeps the alphabetically first file's description and silently drops the others' — in the shipped corpus the two dropped descriptions are precisely the £500 and £2,000 threshold conditions. Seeding is exact word-boundary matching without accent folding or a fallback pass (Rules 25–26) — adequate for an English demonstration corpus and not for a Spanish one. And the graph hook is not fail-open: it has no handler, and a SQLite connect on a missing store creates an empty database as a side-effect (Rule 47) **[v1.2]**. None of this is a criticism of the starter — it is a 250-line Tier 1 demonstration and says so — but a reader who copies it should know which parts this manual replaces and why.

**The A/B's figures.** The published evaluation table gives the per-model figures behind Part 11: 6, 13 and 5 tool calls; 4, 8 and 3 documents read; about 780, 1,180 and 660 tokens of context for the large, mid and small models respectively; 20 s of visible searching on the large model; against 0 calls and about 400 tokens for all three with the graph, in 2 ms. The two arms were built from different inputs (twelve raw documents with decoys versus eight modelled documents without), which §14.3 now names as the caveat **[v1.2]**.

**Sources.** *Applying Knowledge Graphs* (dated 16 August 2026), *Do you even need a knowledge graph?* and *Your First Knowledge Graph* (undated; same author, "Kem", Glitch Cat Club); `github.com/Glitch-Cat-Club/graph-memory-starter` (MIT; commit 496a6e9 as recorded at read time). Cited within them and verified on 2026-09-08 (full canonical citations in Appendix F): Cerebras, "How we built our knowledge base" (blog, July 2026); Anthropic, "Introducing Contextual Retrieval" (19 September 2024); Subramanian et al., "Keyword search is all you need," AAAI 2026, arXiv:2602.23368 — its claim is *over 90% of RAG performance without a vector store*, parity at lower cost, not general superiority; Han et al., "RAG vs. GraphRAG: A Systematic Evaluation and Key Insights," KDD 2026, arXiv:2502.11371 — RAG wins single-hop, graph variants win multi-hop by about 1.6 F1; Hu, Wang and McAuley, MemoryAgentBench, ICLR 2026, arXiv:2507.05257 — the source of the 41.5 / 28.3 / 24.0 / 23.4 / 21.1 figures (Table 3, GPT-4o-mini backbone), which also lists HippoRAG-v2 at 41.6; B. Cherny, Hacker News 43164253, 24 February 2025 — "agentic search out-performed RAG for the kinds of things people use Code for"; Google, Gemini CLI file-system tool docs (`glob`, `grep_search`); Noy and McGuinness, *Ontology Development 101*, Stanford KSL-01-05, 2001, crediting competency questions to Grüninger and Fox (1995); W3C, *Defining N-ary Relations on the Semantic Web*, Working Group Note, 2006; Kùzu (`kuzudb/kuzu`, archived 10 October 2025; LadybugDB is the maintained fork). Reproduce before trusting any figure quoted from them.

### Appendix E — Deliverables checklist **[v1.2]**

Every build produces these, in this layout. An item missing is a gate not passed, not an omission to note.

**Decision and scope**
- `design-notes.md` — Appendix A answered; the pattern on line one (Rule 5); the step reached and the measurement that justified moving up (§1.1); open gates and who owns each; locale (decimal mark, date order, stopword source).
- `baseline.md` — the without-graph measurement on the same questions, taken before the graph was wired (§14.3).

**Specification**
- `questions/tune.yaml` and `questions/held_out.yaml` — competency questions verbatim, with source (user, date), never authored by the agent; about a third held out (§3.1, Part 14).
- `vocabulary.md` — types with grounded definitions and their source (§3.4); predicates with direction and definition; core/domain split; aliases per term; uncertainties; evidence sentences; reviewer name and date (Rule 8).
- `authority.yaml` — one closed rank per source, stable id, version, supersession, permission group, reading cost; marked *provisional* until confirmed by the organisation (Rule 57).
- `precedence.md` — the written policy, in one place (Rule 58).
- `register/identities.yaml` + `register/review-queue.yaml` — golden records and aliases; parked candidates, never merged automatically (§5.3, Rule 18).

**Build**
- `schema.sql` — the three tables plus pattern extensions, versioned (Part 4).
- `prompts/extract.md` — the closed-vocabulary extraction prompt with definitions, evidence and reject rules (Part 12); `prompt_version` recorded in every output file.
- `extraction/<source_id>.json` — one file per source, committed; carries `source_hash`, model, prompt version, nodes, edges with `evidence`, aliases, rejects (Rule 13).
- `build/` — gitignored; rebuilt in CI from `extraction/` (Rule 56); the build fails on any unresolved endpoint (Rule 16) and flags any edge whose quote is not in its source (Part 12).
- `logs/reject.log` — everything off-list, with chunk and sentence (Part 12).

**Retrieval**
- `src/` — folding, locale parameter extractor, two-pass seeding, guarded directional walk, named queries, the pattern's output contract with the verbatim miss line (Parts 7–10); every lever read from configuration with a documented default (§14.4).
- `config/defaults.env` — every lever, its default, its swept plateau, and the date of the last full-stack re-sweep.
- Delivery adapter (hook, pre-processing step, or service) — fail-open, budgeted, verified with malformed input and with the store deleted (Part 11).

**Evaluation and CI**
- `evals/cases.yaml` — every case with `id, shape, question (verbatim), params {as_of, scope, acl}, must_present [ids], must_absent [ids] (non-empty), held_out, source_of_question`; one case per shape in §14.1 at minimum (Rules 61–63).
- `tests/test_params.py` — the parameter extractor as a unit test on locale inputs, including a bare year, an amount followed by a year, two amounts, and both date orders (Rule 38).
- `reports/health.md` — collisions, orphans, predicate concentration, contradictions, review and reject backlogs (Rule 65).
- `reports/contradictions.md` — routed to the owner of each source family (Rule 60).
- `reports/staleness.md` — sources changed since extraction, elapsed windows, quotes no longer found (Rule 74).
- CI pipeline, in this order: rebuild → endpoint gate → evidence re-verification → health → evals → unit tests → reports (Rule 66).

**Operation**
- `logs/telemetry.log` — hit/miss, seeds, alias kind that fired, result ids, ms; no prompt text (Rules 29, 51).
- `logs/miss.log` — folded question text on zero-seed misses only, with retention and a named weekly reader (Rule 30).
- `SCOPE.md` — what the system covers and who to ask for the rest, in the users' language (Part 18).
- `results.md` — held-out score, decoy leakage, seeding hit rate, latency, before/after, swept plateaus; your numbers only (Rule 67).

### Appendix F — Further reading and platform notes **[v1.2]**

Verified on 2026-09-08. Each entry names the section it strengthens or qualifies; where it carries numbers, Rule 67 applies.

**Retrieval evidence.**
- Anthropic, "Introducing Contextual Retrieval," 19 Sep 2024. https://www.anthropic.com/news/contextual-retrieval — model-written chunk headers, contextual BM25 plus embeddings by rank fusion, reranking top ~150 → 20; top-20 failure 5.7% → 3.7% → 2.9% → 1.9%; a knowledge base under ~200k tokens goes in the prompt with caching, no retrieval (§1.1, §2.1).
- S. Bruch, S. Gai, A. Ingber, "An Analysis of Fusion Functions for Hybrid Retrieval," *ACM TOIS* 41(4), 2023, arXiv:2210.11934 — RRF is sensitive to k; a tuned convex combination of normalised scores beats it with a few dozen judged queries (§2.1).
- B. Smith, A. Troynikov, "Evaluating Chunking Strategies for Retrieval," Chroma, 3 Jul 2024; R. Qu, R. Tu, F. Bao, "Is Semantic Chunking Worth the Computational Cost?", arXiv:2410.13070 — fixed 200–400 tokens without overlap is a strong baseline; similarity chunking not reliably better (§2.1).
- N. F. Liu et al., "Lost in the Middle: How Language Models Use Long Contexts," *TACL* 12, 2024, arXiv:2307.03172 — order the contract, keep it short (§10.1).
- D. Wu et al., "LongMemEval," *ICLR 2025*, arXiv:2410.10813 — fact-augmented index keys, time-aware expansion, abstention scored (§2.1, §10.2).
- Cerebras Systems, "How we built our knowledge base," blog, July 2026, https://www.cerebras.ai/blog/how-we-built-our-knowledge-base (returned HTTP 500 on 2026-09-08; mirrored at x.com/cerebras/article/2077822555159945507) — one searchable question per entry as embedding anchor, RRF k = 60, cross-encoder rerank of top 10, 15,000+ questions a day (§2.1).

**When graphs help, and when they do not.**
- D. Edge et al., "From Local to Global: A Graph RAG Approach to Query-Focused Summarization," Microsoft Research, arXiv:2404.16130 (2024) — the original GraphRAG: community summaries for corpus-level sensemaking (Part 2).
- Z. Xiang et al., "When to use Graphs in RAG" (GraphRAG-Bench), *ICLR 2026*, arXiv:2506.05690 — plain RAG equal or better on single-fact questions; graphs ahead on multi-hop; 40× cost spread between graph designs (§1.1, §1.2).
- H. Han et al., "RAG vs. GraphRAG: A Systematic Evaluation and Key Insights," *KDD 2026*, arXiv:2502.11371 — complementary, no consistent winner; LLM-as-judge is order-sensitive (§1.1, §14.3).
- B. Jiménez Gutiérrez et al., "From RAG to Memory" (HippoRAG 2), *ICML 2025*, arXiv:2502.14802 — passage nodes plus Personalised PageRank from several seeds; the graph design that most consistently matches plain retrieval (§8.3).
- Z. Guo et al., "LightRAG," *Findings of EMNLP 2025*, arXiv:2410.05779 — incremental index updates; evaluated by pairwise LLM judgement (Part 12, §14.3).
- Y. Hu, Y. Wang, J. McAuley, "Evaluating Memory in LLM Agents via Incremental Multi-Turn Interactions" (MemoryAgentBench), *ICLR 2026*, arXiv:2507.05257 — Table 3, GPT-4o-mini backbone (§1.1).
- S. Subramanian et al., "Keyword search is all you need," *AAAI 2026*, arXiv:2602.23368 — an agent with only a keyword tool reaches over 90% of RAG performance (§1.1).

**Construction, identity, time.**
- B. Zhang, H. Soh, "Extract, Define, Canonicalize," *EMNLP 2024*, arXiv:2404.03868 — the derive-then-close loop (§3.2).
- A. Guevara Fernández et al., "GraphRAG auto-tuning provides rapid adaptation to new domains," Microsoft Research blog, 9 Sep 2024 — default extraction prompts do not transfer; generate types from a corpus sample (§0.1).
- B. Mo et al., "KGGen" and the MINE benchmark, arXiv:2502.09956 (2025) — plant facts, count survivors; unclustered extraction fragments entities (Part 12, §5.3).
- R. Peeters, A. Steiner, C. Bizer, "Entity Matching using Large Language Models," *EDBT 2025*, arXiv:2310.11244 — LLMs as second-stage judges on the review queue, never the merger (§5.3).
- P. Rasmussen et al., "Zep: A Temporal Knowledge Graph Architecture for Agent Memory," arXiv:2501.13956 (2025); engine github.com/getzep/graphiti — four-timestamp bitemporal edges; invalidate, never delete (§6.2).
- N. F. Noy, D. L. McGuinness, "Ontology Development 101," Stanford KSL-01-05 / SMI-2001-0880, March 2001; competency questions after M. Grüninger and M. S. Fox, IJCAI-95 workshop, 1995 (§3.1).
- N. Noy, A. Rector (eds.), "Defining N-ary Relations on the Semantic Web," W3C Working Group Note, 12 Apr 2006. https://www.w3.org/TR/swbp-n-aryRelations/ (§3.4).

**Security.**
- K. Greshake et al., "Not what you've signed up for: Compromising Real-World LLM-Integrated Applications with Indirect Prompt Injection," *AISec 2023*, arXiv:2302.12173; W. Zou et al., "PoisonedRAG," *USENIX Security 2025*, arXiv:2402.07867; OWASP, "Top 10 for LLM Applications 2025," LLM01 and LLM08 (Part 15).

**Platform notes — Claude Code, verified against `code.claude.com/docs` on 2026-09-08** (the older `docs.anthropic.com/en/docs/claude-code/*` URLs redirect there):
- `UserPromptSubmit` hook: stdout parsed as JSON when it starts and ends with braces; `{"systemMessage": "<one line>", "hookSpecificOutput": {"hookEventName": "UserPromptSubmit", "additionalContext": "<facts>"}}` injects the facts; plain-text stdout is also added as context. `additionalContext` accumulates across turns as system-reminder blocks. **Confirmed.**
- `SessionStart`, `SessionEnd`, `PreCompact`: stdin carries `session_id`, `transcript_path` (may lag the current turn), `cwd`, `hook_event_name`; SessionStart adds `trigger`, SessionEnd adds `reason` and cannot add context; PreCompact can block but cannot add context. SessionEnd hooks share a 1.5 s budget unless a longer per-hook `timeout` raises it (up to 60 s) — spawn detached, as the reference write path does. **Confirmed.** The reference's `session_start.py` emits `additionalContext` on SessionStart, which the current reference does not list for that event — verify empirically.
- `${CLAUDE_PROJECT_DIR}` (project root, exported to the hook process); hook `timeout` in seconds (default 600, 30 on UserPromptSubmit); `claude -p --model <m> --output-format text` for headless calls, with `--no-session-persistence` available. **Confirmed.**
- Output ceilings: tool results above roughly 30,000 characters are replaced by a saved-file path plus a preview (documented); the same wrapper has been observed on hook stdout above about 10 KB (community bug report, Claude Code 2.1.91). Keep injections well under 10 KB (Rule 49).
- `MAX_THINKING_TOKENS=0` turns thinking off except on Fable 5 and 5.1, where it has no effect; for §14.3 pin the same effort level on both arms instead.
- Newer hook events exist (`UserPromptExpansion`, `PostToolBatch`, `Setup`, …); do not assume the event list is closed.

### Appendix G — Change log **[v1.2]**

v1.2 (2026-09-08), from a six-way review: (1) the Part 19 kernel now withholds reverse-beyond-seed *edges* from the result and tests it (Rule 32); reads frontier edges by weight and never lets a terminal edge claim a node (Rule 34); uses symmetric plural variants instead of a one-character trim (Rule 26); defaults `as_of` to today (§6.1); parses `€ 500 2026` as 500 (Rule 38); carries an `evidence` column. (2) Rule 47 no longer lists an empty result as a failure; Rules 46 and 50 are scoped so fail-open, fail-closed and "never gate search" no longer conflict; Rule 51 names the miss-log exception. (3) §0.4 states precedence between the five documents; §0.5 gives an agent an entry procedure, stop-and-ask gates and a "never" list; Appendix E lists deliverables. (4) §1.1 is the renumbered ladder with corrected evidence (four of five systems, HippoRAG 2's tie, the Amazon paper's actual claim, GraphRAG-Bench); §1.3 bucket 1 matches the measured production case; Rule 3 splits bucket 2 by where the hop lives. (5) §2.1 carries the Rule 67 caveat, the reranker counter-evidence, RRF-k and chunking caveats, the build details corrected against the code, and the multilingual-embedder requirement. (6) §3.1 credits Grüninger and Fox; §3.4 says cite the standard, do not import its list. (7) Part 4 carries `evidence` and the columns rules add; pattern extensions moved out of §4.1. (8) §7.1 is "two passes"; "tier" is reserved for the store; "step" for the ladder. (9) §10.3 named queries with deterministic shape matching; a fixed miss sentence; an abstract Pattern A rendering. (10) Part 11 states the A/B corpus caveat, the Windows hook notes, a default for where the prose layer runs, and the observed hook-output ceiling. (11) Part 12 adds the extraction contract and prompt template, the output-file format, the write path as imperatives, and resolves the evidence-quote status (flag not drop; not injected; does not widen Rule 55). (12) Rule 57 asks for a closed 3–5 level scale and allows a labelled provisional classifier. (13) Part 14 scores the blind test on identifiers, adds two case shapes and a non-empty absent set, fixes the misattributed A/B tactic, and adds §14.4 Tuning discipline (Rules 76–78). (14) Part 15 covers content-borne injection and indexer hygiene. (15) Part 18 has a step 0 (measure the current step), the baseline before any graph exists, the register before events, named queries, and a sweep step. (16) Appendix D corrects provenance and attributions; Appendix F holds the verified citations and platform notes. (17) Same day: project manual `04` added — the staged upload-to-chatbot product, the ontology interview, review cards as the review gate, stage labels on every answer, and the visualisation contract; its reference implementation runs the five stages on a synthetic corpus and passes 38 self-tests. (18) Appendix `06` on the ontology added, with a vocabulary linter that runs on the proposal and the competency questions before any extraction.

---

*End of manual.*
