# Building the Upload-to-Chatbot Workbench

**Instructions for Claude Code.** You are building the product described below. Read this whole document before writing code. Sections marked **Rule** are constraints on your output.

This manual is self-contained for *this* project and follows `00-knowledge-graphs-general-manual.md`; where the two disagree, §0.4 of that manual says which wins. Every example here is from this project. Do not import **vocabularies or example domains** from elsewhere — the general manual's mechanisms, yes; its example names, never (its Rule 1).

Version 1.0 · 2026-09-08 · Derived from the general manual v1.2, the router (`02`) and onboarding (`03`) manuals, the GNL lessons (`05`) and the six-way review that produced v1.2. Every code block was executed.

---

## 0. The project

**Patterns B (source routing) and A (fact injection), Part 2 of the general manual, composed and staged, with a prose layer (its §2.1) routed by question shape. Every answer carries the label of the stage that produced it.**

**What it is.** A web application. A user drops a folder of documents. A *project* is created around them: the documents are read, classified by authority, indexed and linked to their principal instruments in seconds; a knowledge graph is extracted in the background; the user is interviewed about their domain to produce the ontology, or lets the model propose one; and a chat opens immediately, answering from whatever stage has completed and saying so. The graph is visible: the user can see the nodes and relations behind every answer, explore them, and confirm or reject what the extraction proposed.

**Who uses it.** Someone who owns a corpus and has questions about it, but neither the time nor the vocabulary of a knowledge engineer. They will not write an ontology file. They will answer six questions, look at a picture, and click *yes*, *no* or *later* on a card.

**Four properties define every decision below.**

**0.1 The chat must open before the graph exists.** A build that takes minutes cannot make the user wait. Stages 1–3 (read, classify, index) are deterministic and run on upload; they carry most of the measured value in document corpora (`05-lessons.md`, lessons 4–5). The graph arrives later and is labelled until confirmed.

**0.2 The ontology is the user's, obtained by interview.** The general manual's Rule 1 and §3.1 stand: the vocabulary is derived from this corpus and these users' questions. In this product the derivation is a **conversation** — competency questions asked back, recurring nouns and verbs proposed as types and predicates, definitions grounded and confirmed — with an explicit option for the model to draft the proposal from a corpus sample (general manual §3.2). Either way the output is a proposal the user reviews, never a schema the model commits.

**0.3 The review cycle is minutes, not weeks.** The general manual's review gate (Rules 54–55) is kept in the schema; the reviewer is the user, and the review instrument is a short card inside the chat. Confirming one card promotes a cluster of proposed facts at once.

**0.4 The graph is shown, not hidden.** A user who cannot see the graph cannot review it, cannot learn the vocabulary from it, and cannot calibrate trust. The visualisation is part of the product's contract, not a demo feature (Part 7).

---

## Table of contents

1. [The staged build](#1-the-staged-build)
2. [The ontology interview](#2-the-ontology-interview)
3. [The store](#3-the-store)
4. [Identity within a project](#4-identity-within-a-project)
5. [Answering: three modes, one label](#5-answering-three-modes-one-label)
6. [Review cards](#6-review-cards)
7. [The graph visualisation](#7-the-graph-visualisation)
8. [Evaluation](#8-evaluation)
9. [Tenancy and permissions](#9-tenancy-and-permissions)
10. [What to say to the user](#10-what-to-say-to-the-user)
11. [Anti-patterns](#11-anti-patterns)
12. [Build order](#12-build-order)
13. [Reference implementation](#13-reference-implementation)
14. [Glossary](#14-glossary)

---

## 1. The staged build

```
drop folder
   ├─ 1. READ        text, headings, versions · one document = one node · stable id    (seconds, no model)
   ├─ 2. CLASSIFY    authority tier · satellite → principal · supersession by pattern  (seconds, no model)
   ├─ 3. INDEX       sections on headings · keyword + meaning legs · label in the chunk (≈ 1 minute)
   │        ↓  chat opens: routing + search, labelled "search" / "reading plan"
   ├─ 4. EXTRACT     strong model, once per document · closed vocabulary · evidence quote
   │        ↓  graph facts available, labelled "proposed"
   └─ 5. CONFIRM     review cards in the chat · promotes proposed → approved · aliases from questions
            ↓  graph facts labelled "approved"
```

**Rule 1.** Stages 1–3 never call a model. Document identity, authority tier and principal-to-satellite links are decided by pattern (file name, title, front matter, folder), because those decisions must be right in seconds without review, and because they are where a document corpus gains most (`05`, lessons 4–5, 16). A wrong pattern is fixed by a card (Part 6), not by a model.

**Rule 2.** The chat opens when stage 3 completes. It never waits for stage 4, and a stage 4 that fails or is still running changes the label on answers, not their availability (general manual Rule 47).

**Rule 3.** Authority is a **closed three-level tier** — *core* (the instrument itself), *supporting* (an annex, amendment, side letter, exhibit: modifies a principal, never replaces it), *peripheral* (invoice, notice, letter, minutes, report) — assigned by pattern at stage 2 and shown to the user as a provisional rank they can correct (general manual Rule 57). Search results are multiplied by tier, and a satellite is never ranked above its principal (general manual Rule 40; `05`, lessons 4–5). This is deterministic structure in the read path, permitted by the general manual's Rule 2.

**Rule 4.** Stage 4 runs per document, in the background, from a queue, with the project's vocabulary in every call (Part 2). Its output is one versioned file per document carrying `source_hash`, `prompt_version`, nodes, edges with `evidence`, aliases and rejects (general manual Part 12). Nothing off the closed vocabulary reaches the store; it reaches the reject log and, if frequent, a card.

**Rule 5.** Every stage writes a **progress record** the interface renders: counts, elapsed time, the current document, the cards ready. The user sees the build happen. A build that is invisible is a build that is not trusted.

---

## 2. The ontology interview

The general manual's §3.1 collects fifteen to thirty real questions and derives types and predicates from them. This product does the same thing as a guided conversation, in the user's language, in under ten minutes. Its output is a `vocabulary.md` proposal (general manual §3.2 step 6) that the user confirms card by card.

### 2.1 The six questions

1. **What will you ask this assistant?** — Ten real questions, in the user's words. The interface offers no examples until the user has typed three, because examples become the questions (general manual Rule 27). These are the competency questions; about a third are held out (Part 8).
2. **Which of these words are the things?** — From the questions and a corpus sample, the system lists recurring nouns; the user confirms which are entity types and names them.
3. **How do they connect?** — Recurring verbs and prepositions between confirmed things are offered as predicates, each with a one-line draft definition and a direction; the user confirms, renames or rejects.
4. **Which documents rule?** — The stage 2 authority tiers, shown as three columns the user can drag between. This is the authority ranking of general manual Rule 57, obtained from the one person who can supply it.
5. **What changes over time, and what depends on an amount?** — For each predicate, a yes/no on validity windows and thresholds; these become the guard and time columns the extraction prompt is told to fill.
6. **Who else may see this project?** — The permission groups (Part 9).

**Rule 6.** The interview never authors the questions. If the user cannot produce ten, the assistant says so, offers the search-only product (stages 1–3), and records that the graph stage is not justified yet (general manual Rule 3, §0.5).

**Rule 7.** Every type and predicate the user confirms gets a written definition and a source: a public standard where one fits, or "home-grown, because…" in the user's words. The definitions travel with every extraction call (general manual §3.4). A confirmed name without a definition is not confirmed.

### 2.2 The model-drafted option

The user may press **"Propose it for me"** at step 2. The system then runs the corpus bootstrap of general manual §3.2 on a sample stratified by document kind — 15–25 documents, the rare kinds included — and returns candidate types and predicates **with evidence**: frequency, two verbatim sentences, document ids, and its own uncertainty flags. The user still walks steps 3–6.

**Rule 8.** A model-drafted vocabulary is a proposal with evidence, never a schema. It is shown with its evidence sentences and its uncertainty flags, and nothing is extracted against it until the user has confirmed each type and predicate (general manual Rule 8). The interface must make the difference visible: model-drafted items carry a distinct marker until confirmed.

**Rule 9.** Both routes end in the same artefact: `vocabulary.md` with types, predicates (direction, definition, source), aliases from the user's questions, the authority tiers, guard and time flags per predicate, uncertainties, and the reviewer (the user) and date. The extraction prompt is generated from this file and only from this file (general manual Rule 56).

---

## 3. The store

Multi-project, one database or one file per project; the shape is the general manual's three tables plus the router's `sources` and `covers`, plus what this product adds: projects, progress, cards, and the labels.

```sql
CREATE TABLE projects (
  project_id  TEXT PRIMARY KEY, name TEXT, owner TEXT, created_at TEXT,
  locale      TEXT,                     -- decimal mark, date order, stopword language (general manual Rule 37)
  scope_text  TEXT                      -- the stated scope shown to users (Part 10)
);
CREATE TABLE sources (
  doc_id      TEXT PRIMARY KEY,         -- stable hash of content; never the path
  project_id  TEXT, title TEXT, path TEXT, kind TEXT,
  tier        TEXT,                     -- core | supporting | peripheral (Rule 3); provisional until confirmed
  tier_confirmed INTEGER DEFAULT 0,
  principal_id TEXT,                    -- for supporting docs: the instrument they modify
  superseded_by TEXT, valid_from TEXT, valid_to TEXT,
  acl_group   TEXT, cost INTEGER, source_hash TEXT
);
CREATE TABLE sections (                 -- the prose layer (stage 3)
  section_id  TEXT PRIMARY KEY, doc_id TEXT, heading TEXT, text TEXT, label TEXT
);
CREATE TABLE entities (id TEXT PRIMARY KEY, project_id TEXT, name TEXT, type TEXT, summary TEXT,
                       merged_into TEXT, status TEXT DEFAULT 'proposed');
CREATE TABLE aliases  (entity_id TEXT, alias TEXT, kind TEXT, origin TEXT);   -- origin: interview | question | extraction
CREATE TABLE relations (
  rel_id TEXT PRIMARY KEY, project_id TEXT,
  source_id TEXT, target_id TEXT, predicate TEXT,
  guard_json TEXT, valid_from TEXT, valid_to TEXT, weight REAL DEFAULT 1.0,
  doc_id TEXT, section_id TEXT, evidence TEXT,   -- provenance and the verbatim sentence (general manual Part 12)
  status TEXT DEFAULT 'proposed',               -- proposed | approved | rejected
  card_id TEXT
);
CREATE TABLE covers (doc_id TEXT, entity_id TEXT, role TEXT, confidence REAL);  -- defines | applies | mentions
CREATE TABLE cards (
  card_id TEXT PRIMARY KEY, project_id TEXT, kind TEXT,   -- tier | principal | merge | relation_cluster | alias | vocabulary
  question TEXT, payload_json TEXT, status TEXT DEFAULT 'open',   -- open | yes | no | later
  created_at TEXT, decided_at TEXT, promotes INTEGER
);
CREATE TABLE progress (project_id TEXT, stage INTEGER, done INTEGER, total INTEGER, ms INTEGER, note TEXT, at TEXT);
CREATE TABLE question_log (project_id TEXT, at TEXT, mode TEXT, seeds INTEGER, result_ids TEXT, ms INTEGER,
                           folded_text TEXT);   -- folded_text only on a zero-seed miss (general manual Rules 30, 51)
CREATE VIEW relations_approved AS SELECT * FROM relations WHERE status = 'approved';
```

**Rule 10.** The chat's fact mode reads `relations_approved` for approved facts and `relations` with `status = 'proposed'` only to produce *labelled* proposed facts; it never mixes the two in one list without the label. A bare unfiltered read of `relations` in the answer path is a defect (general manual Rule 54).

**Rule 11.** Every relation carries `doc_id`, `section_id` and `evidence`. On every rebuild the evidence sentence is re-verified against the section; a relation whose sentence is gone is flagged and its card reopened (general manual Rule 74). Mechanical facts (tier, principal link, supersession) record the pattern that produced them in `evidence` instead of a sentence.

**Rule 12.** The database is disposable per project: it is rebuilt from the documents plus the versioned extraction files plus the card decisions. Card decisions are therefore data (`cards`), not edits to the graph, and survive a rebuild (general manual Rules 13, 56).

---

## 4. Identity within a project

**Rule 13.** One document, one node. A file split into page files, or the same instrument uploaded twice under two names, is detected at stage 1 by content hash and by title pattern and offered as a *merge* card before anything else is built. A corpus with broken identity puts a ceiling on every later stage (`05`, lesson 16).

**Rule 14.** Entity identity is name-derived within a project (`uuid5(project, type, folded name)`), with the general manual's two detectors — punctuation-stripped clash and always-together co-occurrence — producing *merge* cards, never merges (general manual Rules 17–19). Merges are recorded as `merged_into` and shown in the visualisation as one node with its aliases.

**Rule 15.** Aliases come from three origins and the origin is stored: the interview (the user's own words for a thing), the user's questions in the chat (every question that seeds through pass 2 or misses becomes an alias candidate), and extraction (short forms in the documents). Question-origin aliases are matched first (general manual Rule 28).

---

## 5. Answering: three modes, one label

Every answer is produced by exactly one of three modes and says which. The label is not decoration: it tells the user how much weight to put on the answer before acting (general manual Rule 6; `03`, Rule 32).

| Mode | Label shown | When | What is used |
|---|---|---|---|
| Reading plan | `plan de lectura · N documentos · autoridad aplicada` | Stage 3 done; the question seeds on an entity or a document | Sections and documents ranked by keyword + meaning, multiplied by tier, satellites attached after their principal; the model reads the named sections and answers with citations |
| Graph facts | `grafo · N hechos · aprobados` or `grafo · N hechos · propuestos — verificar antes de actuar` | Stage 4 has produced facts reachable from the seeds | Bounded walk over approved relations (directional discipline, guards, windows); proposed relations are walked separately and rendered under their own label |
| Search | `búsqueda · N secciones` | Nothing seeds; the question is prose-shaped | The two-leg search over sections, with the source label in every hit |
| Miss | `no consta · temas cercanos: … · pregunte a …` | Nothing seeds and search returns nothing above threshold | Near-miss candidates by token overlap; the project owner or the document family's owner |

**Rule 16.** Route by question shape, deterministically. A question that names an amount, a date, a role or a person and seeds on the graph goes to graph facts first and a reading plan second; a question with no seeds goes to search; the model never chooses the mode (general manual §10.3, Rule 46).

**Rule 17.** Authority questions — who approves, who signs, up to what amount, by when — fail closed while the graph holds no *approved* chain for them: the answer is the proposed facts under their label if any exist, otherwise the loud miss naming who to ask. Search is not offered as a substitute for that answer; it remains available for the next question (general manual Rule 50 scoped exception; `03`, Rule 30).

**Rule 18.** Graph facts are rendered as declarative statements with provenance, the chain first, guards and windows beside it, and the evidence sentence available on demand (in the visualisation, on hover), never injected by default (general manual Rules 24, 45, Part 12).

**Rule 19.** The reading plan never contains document content; it names sections with a reason (which entity, at what hop, which role) and a reading cost, principal first, its in-force satellites next (`02`, Rules 1–2, 17). The model then reads.

**Rule 20.** Every answer, including the miss, ends with the same one-line footer: mode, counts, elapsed time, and which alias fired (general manual Rules 29, 42, 51). The question log stores identifiers and the mode; the folded question text only on a zero-seed miss.

---

## 6. Review cards

The card is the product's review gate. It replaces the two-week vocabulary review cycle with decisions a busy owner makes in seconds, and it is generated by the system, never written by the user.

| Card kind | Generated when | Question shown | Yes promotes |
|---|---|---|---|
| `tier` | Stage 2, for every core document and for any document whose kind is ambiguous | "These 14 look like the principal instruments. Correct?" | `tier_confirmed`; nothing else |
| `principal` | Stage 2, for each supporting document | "Anexo II amends Contrato marco 2024?" | The satellite link and every proposed relation extracted from that annex that targets the principal |
| `merge` | Stage 1 (documents) and stage 4 (entities) | "Are *Contrato marco* and *Contrato Marco 2024 v2* the same document?" | `merged_into`; aliases moved |
| `vocabulary` | Interview step 2–3, and whenever the reject log shows one off-list predicate ≥ 5 times | "The documents keep saying *garantiza*. Add it as a relation? Draft definition: …" | The type or predicate into `vocabulary.md`; a re-extraction of affected documents |
| `relation_cluster` | Stage 4, grouping proposed relations by (document, predicate) | "Contrato marco §14.3 says late arrival is penalised under Enmienda 01. 12 facts. Confirm?" with the evidence sentences | All relations in the cluster to `approved` |
| `alias` | A question seeds by pass 2 or misses, and a near-miss is plausible | "You asked *¿quién firma?* — did you mean *Delegación de firma*?" | A `question`-origin alias |

**Rule 21.** Cards are ranked by **leverage**: the number of proposed facts a *yes* would promote, times the number of questions that have touched them. The first card the user sees is the one whose answer unblocks the most.

**Rule 22.** A card shows its evidence: the sentence, the section, the document. A card without evidence is not shown. *No* rejects the cluster and writes the reason to the reject log; *later* leaves everything proposed and labelled; nothing is ever promoted by silence or by timeout (general manual Rules 18, 55).

**Rule 23.** Confirming a card is the only path from proposed to approved. Not the extraction's confidence, not a threshold on how many documents agree, not a model's judgement. The card record is the audit trail: who, when, what it promoted.

**Rule 24.** Cards never block the chat. They are offered beside answers, in the visualisation, and in a queue; the user may ignore all of them and use a search-and-routing product that is honest about being one.

---

## 7. The graph visualisation

The visualisation exists for three reasons: review (a user cannot confirm what they cannot see), vocabulary (a user learns what the assistant calls things by seeing them), and calibration (a user who sees "proposed" in amber and "approved" in green knows what to trust). It is not a picture of the whole graph.

### 7.1 What is shown

**Rule 25.** The default view is the **answer's ego-graph**: the seeds, the chain the walk followed, the documents selected, and one ring of context — never the whole project. A whole-graph view of a few thousand nodes is a hairball nobody can read; it is offered only as a zoomed-out overview with clustering by document family, and the user drills into it.

**Rule 26.** Visual encoding is fixed and documented in a legend the user can open:

| Element | Encoding |
|---|---|
| Entity type | Shape and colour by type (from `vocabulary.md`); at most eight distinct types on screen |
| Document node | A rectangle, sized by reading cost, with the tier as a border weight (core heavy, supporting medium, peripheral hairline) |
| Predicate | Arrow with the predicate name as a short label; direction always drawn |
| Approved / proposed / rejected | Solid green edge / dashed amber edge / hidden by default |
| Guard on an edge | A small tag on the edge (`> 5.000 €`), greyed when the current question does not satisfy it |
| Validity window | A time bar under the edge label; edges outside the selected date are drawn faint |
| Seed | A pulse on the node when the question is replayed |
| The hop the question never named | Highlighted stroke; the caption says so |
| Satellite → principal | A bracket drawn from the annex to the instrument, principal first |
| Merged entity | One node, aliases listed on hover |

**Rule 27.** Every node and edge shows its **provenance on hover or tap**: document title, section, and the evidence sentence for relations. A click on the document opens the section. Nothing in the visualisation is unsourced.

**Rule 28.** The visualisation is **replayable and didactic**. For any answer the user can press *replay* and watch: (1) *seed* — the matched aliases pulse; (2) *walk* — edges light up hop by hop, edges that fail a guard or a window flash and fade, reverse-beyond-seed edges are shown greyed with the note "not followed: shared role"; (3) *select* — the documents chosen by the plan appear with their reasons. A date control lets the user move the "as of" date and watch windowed edges appear and disappear; an amount control does the same for guards. This is how a non-technical owner understands, in one minute, what the graph does and why it chose those documents.

### 7.2 Interaction

- **Click a node**: its ego-graph, its aliases, its documents, and its open cards.
- **Click an edge**: evidence sentence, document and section, status, guard and window; the *confirm* / *reject* / *later* controls of its card, in place.
- **Click a document**: its tier, principal or satellites, its sections, and the relations extracted from it.
- **Search box**: seeds the graph exactly as the chat does, so the user sees what the assistant would see.
- **Filters**: by status (show proposed / hide rejected), by document family, by date, by type.
- **Layout**: force-directed with document nodes pinned to a band below the entities, so the two layers — the things and the sources — read as two layers. Layout is deterministic per project (seeded), so the picture does not jump between sessions.

**Rule 29.** Never let the visualisation write to the graph except through a card. Dragging a node changes layout, not data; editing a label opens an *alias* or *vocabulary* card. This is the general manual's Rule 41 applied to a picture.

**Rule 30.** The visualisation degrades honestly: before stage 4 it shows documents, tiers and satellite links only, with the caption "graph facts not yet extracted"; while stage 4 runs it fills in, amber; permissions filter it exactly as they filter answers (Part 9), and the layout does not reveal by its shape that hidden nodes exist.

### 7.3 Implementation notes

Render on Canvas or WebGL, not DOM nodes, above a few hundred elements. Compute layout in a worker. Ship the ego-graph as one JSON object per answer — `nodes[]`, `edges[]`, `documents[]`, `seeds[]`, `path[]`, `as_of`, `params` — produced by the same code that produced the answer (the reference implementation's `graph_view()`), so picture and answer cannot disagree. Colours come from the theme tokens; the legend is generated from `vocabulary.md`, not hand-coded.

---

## 8. Evaluation

**Rule 31.** Assert on identifiers: document ids for the reading plan, relation ids for facts, and the mode label. Never on answer text (general manual Rule 61).

**Rule 32.** The eval suite is generated as the project is built, not written afterwards: the interview's held-out third of competency questions is the blind test; every confirmed `relation_cluster` card generates a trap case (the question that chain answers, the ids that must be present, a decoy that must be absent — the superseded version, the other branch of a guard, the same question outside a window); every `principal` card generates a routing case (principal first, satellite attached, superseded absent).

**Rule 33.** Protect recall in the reading plan and decoy leakage in the graph: a missing document or a leaked decoy fails the build; moderate precision is tolerated (general manual Rule 64; `02`, Rule 33).

**Rule 34.** Measure the stages separately and cumulatively — search alone, plus authority and satellites, plus approved graph facts — on the same held-out questions, so the value of each stage is known on this corpus and not assumed from this manual (general manual Rule 67). Report the ladder to the user in the project's results page in their own numbers.

**Rule 35.** Every lever — tier multipliers, satellite penalty, hop bound, edge cap, fuzzy threshold, card leverage weights — is project configuration with a default that is a no-op where it does not apply; sweep them on the tuning set, sit at the centre of the plateau, re-sweep once the stack is complete (general manual §14.4, Rules 76–78; `05`, lessons 10, 14b, 14c).

Case shapes to cover, in addition to the general manual's §14.1: **stage label** (the same question before and after a card is confirmed carries `proposed` then `approved`); **chat before graph** (a question during stage 4 gets a reading plan, not an error); **card promotion** (confirming one cluster changes exactly its relations and nothing else); **rebuild survives decisions** (a full rebuild reproduces the same approved set from the cards); **visualisation parity** (the ego-graph JSON for an answer contains exactly the relation and document ids the answer cites).

---

## 9. Tenancy and permissions

**Rule 36.** A project is the unit of isolation: its own database or schema, its own vocabulary, its own aliases, its own cards. Nothing crosses projects — not entities, not aliases, not embeddings. A shared "organisation graph" is a later product with its own manual.

**Rule 37.** Permission groups from the interview apply inside every query — reading plan, facts, search, visualisation — never after (general manual Rule 71). Entity summaries are derived only from documents at the lowest sensitivity level in the project, or the project is partitioned by sensitivity (general manual Rule 72). Result counts and the visualisation's shape do not vary observably by permission where that is itself disclosure (general manual Rule 73).

**Rule 38.** Personal data supplied to answer a question (a user's own dates, their role) lives in the session and is echoed in the answer's scope line; it is never written to the project (general manual Rule 22).

**Rule 39.** Uploaded documents are the user's; the extraction files, the reject log and the cards are the project's audit trail; the built database is disposable. Deleting a project deletes all three and the logs, including the folded miss-log text.

---

## 10. What to say to the user

**10.1 The stated scope.** On project creation, and on the results page, the product writes the scope in the user's words: which document families and question shapes are covered, and who to ask for the rest. An assistant presented as complete is trusted incorrectly (`03`, §10.2).

**10.2 What "proposed" means.** One sentence, shown the first time the label appears: "The model read this in your documents; nobody has confirmed it yet. The sentence it came from is one click away."

**10.3 What the cards are for.** "Each *yes* turns a set of proposed facts into facts the assistant may state as such. *Later* costs nothing."

**10.4 Coverage is partial and the miss is the product working.** A loud miss with a named owner is shown as a feature, not an apology.

**10.5 The graph is cheap to run and expensive to be right.** The owner's ten minutes of interview and their cards are the expensive part, and they are the reason the assistant can be trusted (general manual §1.1).

---

## 11. Anti-patterns

- Waiting for the graph before opening the chat (Rule 2).
- Letting the model decide the authority tier or the principal link at stage 2 (Rule 1).
- Extracting against a model-drafted vocabulary nobody confirmed (Rule 8).
- Auto-approving relations because several documents agree, or because confidence is high (Rule 23).
- Mixing proposed and approved facts in one list without the label (Rule 10).
- Answering an authority question from search while the graph holds no approved chain (Rule 17).
- A whole-graph hairball as the default view (Rule 25).
- A visualisation that edits the graph directly (Rule 29).
- A layout or a count that reveals restricted nodes exist (Rules 30, 37).
- Cross-project entities or aliases (Rule 36).
- Writing the eval suite after the build instead of generating it from the interview and the cards (Rule 32).
- Quoting this manual's or any demonstration's figures to the user instead of the project's own results ladder (Rule 34).

---

## 12. Build order

1. Implement stages 1–3 with the progress record and the tier / principal / merge cards; open the chat on stage 3 with the reading-plan and search modes and their labels. Measure search alone on a first corpus.
2. Implement the interview as a state machine producing `vocabulary.md`, with the model-drafted option returning a proposal with evidence. Both routes end in the same file.
3. Generate the extraction prompt from `vocabulary.md`; implement stage 4 with versioned per-document output, the evidence gate and the reject log; relations enter as proposed.
4. Implement the fact mode over approved relations with directional discipline, guards, windows and the proposed/approved labels; the routing rule of Rule 16; the loud miss with owner.
5. Implement `relation_cluster`, `vocabulary` and `alias` cards with leverage ranking; confirm promotes; rebuild reproduces decisions.
6. Implement `graph_view()` and the visualisation: ego-graph default, legend from the vocabulary, provenance on hover, replay with date and amount controls, cards in place.
7. Generate the eval suite from the held-out questions and the cards; run the stage ladder; sweep the levers; write the results page in the user's numbers.
8. Permissions inside every query and the visualisation; the project deletion path.
9. Ship one project narrow, with the stated scope; read the miss log and the reject log weekly for the first quarter.

---

## 13. Reference implementation

A single file that runs the five stages on a synthetic Spanish procurement corpus, holds the interview as data, produces the vocabulary proposal, extracts with a deterministic stand-in for the model (the patterns are the *shape* of what a model returns, including a wrong quote the evidence gate must drop), generates cards, answers in the three modes with labels, exports the ego-graph for the visualisation, and self-tests every rule that can be tested without a browser. Entity and document names are this project's synthetic example, not a vocabulary to adopt.

```python
"""Upload-to-chatbot workbench: the five stages, the interview, cards, three answer
modes with labels, and the ego-graph export for the visualisation.

The extraction step is a deterministic stand-in for a model call: it returns the
same JSON shape a model would (nodes, edges with evidence, aliases, rejects) and
deliberately includes one edge whose evidence is not in the source, so the
evidence gate has something to drop. Replace `extract_stub` with the model call;
keep everything around it.
"""
from __future__ import annotations

import hashlib
import json
import re
import sqlite3
import sys
import time
import unicodedata
import uuid

# --------------------------------------------------------------------------- #
# Synthetic corpus: title -> text. Front matter is optional and mechanical.
# --------------------------------------------------------------------------- #
CORPUS = {
    "Contrato marco de suministro 2024 (v4)": """# Objeto
El presente contrato marco regula el suministro entre las partes.
# Aprobación de compras
Toda compra de importe superior a 5.000 euros requiere aprobación del Responsable de compras.
Las compras de importe igual o inferior a 5.000 euros son aprobadas por el Jefe de unidad.
# Penalizaciones
El retraso en la entrega se penaliza según el anexo de penalizaciones.""",
    "Anexo II — Penalizaciones (Contrato marco de suministro 2024)": """# Penalizaciones
Cada día de retraso en la entrega devenga una penalización del 0,5 por ciento del pedido.""",
    "Enmienda 01/2025 al Contrato marco de suministro 2024": """# Modificación
Desde el 1 de enero de 2025 la penalización por retraso pasa al 1 por ciento del pedido.""",
    "Contrato marco de suministro 2024 (v3, sustituido)": """# Aprobación de compras
Toda compra de importe superior a 3.000 euros requiere aprobación del Responsable de compras.""",
    "Organigrama y responsables 2026": """# Responsables
El puesto de Responsable de compras está ocupado por Marta Nieto.
El puesto de Jefe de unidad está ocupado por Andrés Vila.""",
    "Delegaciones y suplencias 2026": """# Suplencias
Marta Nieto está sustituida por Luis Pardo del 1 al 31 de agosto de 2026.""",
    "Política de viajes y dietas 2026": """# Aprobación
Los gastos de viaje son aprobados por el Jefe de unidad.""",
    "Factura 2026-0417 — pedido de material": """# Factura
Pedido de material de oficina por importe de 5.200 euros. Aprobación de compras adjunta.""",
    "Carta al proveedor sobre la aprobación de compras": """# Carta
Les recordamos que la aprobación de compras corresponde al Responsable de compras.""",
}
ACL = {"Delegaciones y suplencias 2026": "direccion"}

# --------------------------------------------------------------------------- #
# Helpers
# --------------------------------------------------------------------------- #
def fold(t: str) -> str:
    t = unicodedata.normalize("NFKD", t.lower())
    t = "".join(c for c in t if not unicodedata.combining(c))
    return " ".join(re.sub(r"[^\w\s]", " ", t).split())


def _variants(tok: str) -> set:
    out = {tok}
    if len(tok) > 3 and tok.endswith("s"):
        out.add(tok[:-1])
    if len(tok) > 4 and tok.endswith("es"):
        out.add(tok[:-2])
    return out


STOP = {"a", "al", "de", "del", "el", "en", "es", "la", "las", "lo", "los", "me", "mi", "para",
        "por", "que", "quien", "se", "si", "su", "un", "una", "y", "como", "cuando", "hay", "con"}
NOW = "2026-09-08"


def doc_id_for(title: str, text: str) -> str:
    return "D" + hashlib.sha1((title + "\n" + text).encode("utf-8")).hexdigest()[:8]


def eid(project: str, type_: str, name: str) -> str:
    return str(uuid.uuid5(uuid.NAMESPACE_OID, f"{project}:{type_}:{fold(name)}"))


def extract_amount(q: str):
    m = (re.search(r"(\d+(?:[.,]\d+)*(?: \d{3}(?!\d))*)\s*(?:eur\b|euros?\b|€)", q.lower())
         or re.search(r"€\s*(\d+(?:[.,]\d+)*)", q.lower()))
    if not m:
        return None
    raw = re.sub(r"\s", "", m.group(1)).rstrip(".")
    raw = raw.replace(".", "").replace(",", ".") if "," in raw else \
        (raw.replace(".", "") if re.fullmatch(r"\d{1,3}(\.\d{3})+", raw) else raw)
    try:
        v = float(raw)
    except ValueError:
        return None
    return v or None


MONTHS = {"enero": "01", "febrero": "02", "marzo": "03", "abril": "04", "mayo": "05", "junio": "06",
          "julio": "07", "agosto": "08", "septiembre": "09", "octubre": "10", "noviembre": "11", "diciembre": "12"}


def extract_date(q: str, default: str):
    for name, mm in MONTHS.items():
        if re.search(rf"\b{name}\b", q.lower()):
            return f"2026-{mm}-15"
    return default


# --------------------------------------------------------------------------- #
# Stage 1-2: read and classify, no model
# --------------------------------------------------------------------------- #
KIND_PATTERNS = [  # (regex on the title, kind, tier)
    (r"^anexo|^exhibit|^side letter|^enmienda|^adenda|^garant", "satellite", "supporting"),
    (r"^factura|^aviso|^carta|^acta|^informe|^nota", "operational", "peripheral"),
    (r"sustituido|superseded|\(v[0-9]+,", "superseded", "core"),
    (r"^contrato|^pol[ií]tica|^reglamento|^organigrama|^delegacion", "instrument", "core"),
]


def classify(title: str):
    t = fold(title)
    for pat, kind, tier in KIND_PATTERNS:
        if re.search(pat, t):
            return kind, tier
    return "unknown", "supporting"          # ambiguous: a tier card is generated


def principal_of(title: str, titles: list) -> str | None:
    """A satellite names its principal in parentheses or after 'al/a la'. Pattern, not model."""
    m = re.search(r"\((.+?)\)|\bal?\s+(contrato.+)$", title, flags=re.I)
    if not m:
        return None
    want = fold(m.group(1) or m.group(2))
    for cand in titles:
        if cand != title and fold(cand).startswith(want.split(" (")[0]) and "sustituido" not in fold(cand):
            return cand
    return None


# --------------------------------------------------------------------------- #
# Stage 4 stand-in for the model: closed vocabulary, evidence per edge
# --------------------------------------------------------------------------- #
def extract_stub(title: str, text: str, vocabulary: dict) -> dict:
    """Returns what a model returns. Patterns stand in for judgement; the SHAPE
    is the contract: nodes, edges with evidence, aliases, rejects (00 Part 12)."""
    nodes, edges, rejects = {}, [], []
    preds = set(vocabulary["predicates"])

    def node(name, type_):
        nodes[(type_, name)] = {"name": name, "type": type_}
        return name

    for sent in re.split(r"(?<=[.])\s+|\n", text):
        s = sent.strip()
        if not s or s.startswith("#"):
            continue
        m = re.search(r"importe superior a ([\d.]+) euros requiere aprobaci[oó]n del (.+?)\.?$", s)
        if m:
            edges.append({"source": node("Compras", "POLICY"), "predicate": "requiere_aprobacion_de",
                          "target": node(m.group(2), "ROLE"),
                          "guard": {"amount_gt": float(m.group(1).replace(".", "")), "currency": "EUR"},
                          "evidence": s})
            continue
        m = re.search(r"igual o inferior a ([\d.]+) euros son aprobadas por el (.+?)\.?$", s)
        if m:
            edges.append({"source": node("Compras", "POLICY"), "predicate": "aprobada_por",
                          "target": node(m.group(2), "ROLE"),
                          "guard": {"amount_lte": float(m.group(1).replace(".", "")), "currency": "EUR"},
                          "evidence": s})
            continue
        m = re.search(r"^Los gastos de viaje son aprobados por el (.+?)\.?$", s)
        if m:
            edges.append({"source": node("Viajes", "POLICY"), "predicate": "aprobada_por",
                          "target": node(m.group(1), "ROLE"), "evidence": s})
            continue
        m = re.search(r"puesto de (.+?) est[aá] ocupado por (.+?)\.?$", s)
        if m:
            edges.append({"source": node(m.group(1), "ROLE"), "predicate": "ocupado_por",
                          "target": node(m.group(2), "PERSON"), "evidence": s})
            continue
        m = re.search(r"(.+?) est[aá] sustituida por (.+?) del (\d+) al (\d+) de (\w+) de (\d{4})", s)
        if m:
            mm = MONTHS[m.group(5)]
            edges.append({"source": node(m.group(1), "PERSON"), "predicate": "sustituida_por",
                          "target": node(m.group(2), "PERSON"),
                          "valid_from": f"{m.group(6)}-{mm}-{int(m.group(3)):02d}",
                          "valid_to": f"{m.group(6)}-{mm}-{int(m.group(4)):02d}", "evidence": s})
            continue
        if "penaliza" in fold(s) and "retraso" in fold(s):
            edges.append({"source": node("Compras", "POLICY"), "predicate": "penalizada_por",
                          "target": node("Retraso en la entrega", "EVENT"), "evidence": s})
            continue
        if "corresponde al" in s:      # off-vocabulary predicate -> reject log, never the store
            rejects.append({"kind": "predicate", "text": "corresponde_a", "sentence": s})
    if fold(title).startswith("organigrama"):
        # A hallucinated quote: the evidence gate must drop this edge.
        edges.append({"source": node("Jefe de unidad", "ROLE"), "predicate": "ocupado_por",
                      "target": node("Persona Inventada", "PERSON"),
                      "evidence": "El Jefe de unidad es Persona Inventada."})
    edges = [e for e in edges if e["predicate"] in preds or rejects.append(
        {"kind": "predicate", "text": e["predicate"], "sentence": e["evidence"]})]
    return {"nodes": list(nodes.values()), "edges": edges, "rejects": rejects,
            "aliases": [{"entity": "Compras", "alias": "aprobación de compras", "kind": "name"}]}


# --------------------------------------------------------------------------- #
# The interview (Part 2) and the vocabulary proposal
# --------------------------------------------------------------------------- #
INTERVIEW = [
    "1. ¿Qué le va a preguntar a este asistente? Escriba diez preguntas reales, con sus palabras.",
    "2. De estas palabras que se repiten, ¿cuáles son las cosas? Nómbrelas.",
    "3. ¿Cómo se conectan? Confirme, renombre o rechace cada relación y su definición.",
    "4. ¿Qué documentos mandan? Mueva cada documento a su columna: principal, soporte, periférico.",
    "5. ¿Qué relaciones cambian con el tiempo o dependen de un importe?",
    "6. ¿Quién más puede ver este proyecto?",
]


def interview(answers: dict, model_drafted: bool = False) -> dict:
    """Deterministic state machine. `answers` holds the user's replies; when
    model_drafted is True, step 2-3 candidates come from the corpus sample with
    evidence and are marked as such until confirmed (Rule 8)."""
    questions = [q.strip() for q in answers["questions"] if q.strip()]
    if len(questions) < 10:
        return {"ok": False, "reason": "fewer than ten real questions; offer search-only (Rule 6)"}
    held_out = questions[::3]                      # about a third, deterministic
    tune = [q for q in questions if q not in held_out]
    types = {t: {"definition": d, "source": src, "confirmed": True}
             for t, d, src in answers["types"]}
    preds = {p: {"direction": dirn, "definition": d, "source": src, "guard": g, "window": w, "confirmed": True}
             for p, dirn, d, src, g, w in answers["predicates"]}
    proposal = {"ok": True, "types": types, "predicates": preds, "tune": tune, "held_out": held_out,
                "tiers": answers.get("tiers", {}), "groups": answers.get("groups", ["all"]),
                "aliases": [(a, e) for a, e in answers.get("aliases", [])],
                "model_drafted": [], "uncertainties": []}
    if model_drafted:
        # Candidate predicates from the sample, with evidence; unconfirmed until the user says so.
        for p, ev in [("penalizada_por", "El retraso en la entrega se penaliza según el anexo de penalizaciones."),
                      ("corresponde_a", "la aprobación de compras corresponde al Responsable de compras")]:
            proposal["model_drafted"].append({"predicate": p, "evidence": [ev], "confirmed": False})
        proposal["uncertainties"].append("corresponde_a may be the same concept as aprobada_por")
    return proposal


def vocabulary_md(p: dict) -> str:
    lines = ["# vocabulary.md — proposal", "", "## Types"]
    lines += [f"- **{t}** — {v['definition']} (source: {v['source']})" for t, v in p["types"].items()]
    lines += ["", "## Predicates"]
    lines += [f"- **{k}** ({v['direction']}) — {v['definition']} (source: {v['source']}; guard: {v['guard']}; window: {v['window']})"
              for k, v in p["predicates"].items()]
    if p["model_drafted"]:
        lines += ["", "## Model-drafted, NOT confirmed"]
        lines += [f"- {d['predicate']} — evidence: «{d['evidence'][0]}»" for d in p["model_drafted"]]
    lines += ["", "## Held-out questions (blind test)"] + [f"- {q}" for q in p["held_out"]]
    return "\n".join(lines)


# --------------------------------------------------------------------------- #
# The workbench
# --------------------------------------------------------------------------- #
SCHEMA = """
CREATE TABLE sources (doc_id TEXT PRIMARY KEY, title TEXT, kind TEXT, tier TEXT, tier_confirmed INTEGER DEFAULT 0,
  principal_id TEXT, superseded_by TEXT, acl_group TEXT, cost INTEGER, source_hash TEXT, text TEXT);
CREATE TABLE sections (section_id TEXT PRIMARY KEY, doc_id TEXT, heading TEXT, text TEXT, label TEXT);
CREATE TABLE entities (id TEXT PRIMARY KEY, name TEXT, type TEXT, status TEXT DEFAULT 'proposed');
CREATE TABLE aliases (entity_id TEXT, alias TEXT, kind TEXT, origin TEXT);
CREATE TABLE relations (rel_id TEXT PRIMARY KEY, source_id TEXT, target_id TEXT, predicate TEXT, guard_json TEXT,
  valid_from TEXT, valid_to TEXT, weight REAL DEFAULT 1.0, doc_id TEXT, section_id TEXT, evidence TEXT,
  status TEXT DEFAULT 'proposed', card_id TEXT);
CREATE TABLE covers (doc_id TEXT, entity_id TEXT, role TEXT, confidence REAL);
CREATE TABLE cards (card_id TEXT PRIMARY KEY, kind TEXT, question TEXT, payload_json TEXT, status TEXT DEFAULT 'open',
  promotes INTEGER, leverage REAL);
CREATE TABLE progress (stage INTEGER, done INTEGER, total INTEGER, ms INTEGER, note TEXT);
CREATE TABLE rejects (doc_id TEXT, kind TEXT, text TEXT, sentence TEXT);
CREATE TABLE question_log (mode TEXT, seeds INTEGER, result_ids TEXT, ms INTEGER, folded_text TEXT);
CREATE VIEW relations_approved AS SELECT * FROM relations WHERE status = 'approved';
"""
TIER_MULT = {"core": 1.0, "supporting": 0.5, "peripheral": 0.2}     # defaults to sweep (Rule 35)
ROLE_WEIGHT = {"defines": 1.0, "applies": 0.6, "mentions": 0.25}
GENERIC_WEIGHT = 0.5


class Workbench:
    def __init__(self, project="proj", locale="es-ES"):
        self.project, self.locale = project, locale
        self.db = sqlite3.connect(":memory:")
        self.db.executescript(SCHEMA)
        self.vocabulary = None

    # ---- stage 1-2 ------------------------------------------------------- #
    def upload(self, corpus: dict, acl: dict):
        t0 = time.perf_counter()
        titles = list(corpus)
        for title, text in corpus.items():
            kind, tier = classify(title)
            did = doc_id_for(title, text)
            self.db.execute("INSERT INTO sources VALUES (?,?,?,?,0,NULL,NULL,?,?,?,?)",
                            (did, title, kind, tier, acl.get(title, "all"), len(text) // 4,
                             hashlib.sha1(text.encode()).hexdigest(), text))
            for i, (heading, body) in enumerate(self._sections(text)):
                self.db.execute("INSERT INTO sections VALUES (?,?,?,?,?)",
                                (f"{did}#{i}", did, heading, body, f"[{title} § {heading}]"))
            if kind == "unknown":
                self._card("tier", f"¿«{title}» es un instrumento principal, un documento de soporte o uno periférico?",
                           {"doc_id": did}, promotes=0)
        by_title = {r[1]: r[0] for r in self.db.execute("SELECT doc_id, title FROM sources")}
        for title in titles:
            kind, _ = classify(title)
            if kind == "satellite":
                p = principal_of(title, titles)
                if p:
                    self.db.execute("UPDATE sources SET principal_id=? WHERE title=?", (by_title[p], title))
                    self._card("principal", f"¿«{title}» modifica a «{p}»?",
                               {"doc_id": by_title[title], "principal_id": by_title[p]}, promotes=0)
            if kind == "superseded":
                base = fold(title.split(" (")[0])
                live = [t for t in titles if fold(t).startswith(base) and "sustituido" not in fold(t)]
                if live:
                    self.db.execute("UPDATE sources SET superseded_by=? WHERE title=?", (by_title[live[0]], title))
        self.db.execute("INSERT INTO progress VALUES (1,?,?,?,?)", (len(titles), len(titles),
                        int((time.perf_counter() - t0) * 1000), "read + classified, no model"))

    @staticmethod
    def _sections(text):
        out, heading, buf = [], "inicio", []
        for line in text.splitlines():
            if line.startswith("# "):
                if buf:
                    out.append((heading, " ".join(buf)))
                heading, buf = line[2:].strip(), []
            elif line.strip():
                buf.append(line.strip())
        if buf:
            out.append((heading, " ".join(buf)))
        return out

    def _card(self, kind, question, payload, promotes, leverage=None):
        cid = "C" + hashlib.sha1((kind + question).encode()).hexdigest()[:6]
        self.db.execute("INSERT OR IGNORE INTO cards VALUES (?,?,?,?,'open',?,?)",
                        (cid, kind, question, json.dumps(payload, ensure_ascii=False), promotes,
                         leverage if leverage is not None else float(promotes)))
        return cid

    # ---- stage 3: the prose layer (keyword leg only in this reference) ---- #
    def search(self, question, acl=("all",), k=3):
        toks = {v for t in fold(question).split() if t not in STOP and len(t) > 3 for v in _variants(t)}
        hits = []
        for sid, did, heading, text, label in self.db.execute("SELECT * FROM sections"):
            tier, group, superseded = self.db.execute(
                "SELECT tier, acl_group, superseded_by FROM sources WHERE doc_id=?", (did,)).fetchone()
            if superseded or (group != "all" and group not in acl):
                continue
            words = {v for t in fold(heading + " " + text).split() for v in _variants(t)}
            overlap = len(toks & words)
            if overlap:
                hits.append((overlap * TIER_MULT[tier], sid, did, label))    # authority as multiplier (Rule 3)
        hits.sort(key=lambda h: -h[0])
        return hits[:k]

    # ---- stage 4: extract with the evidence gate ------------------------- #
    def extract_all(self, vocabulary: dict):
        self.vocabulary = vocabulary
        t0, n = time.perf_counter(), 0
        # Superseded documents are dead: searchable by design (Rule 3), never extracted,
        # never routed to (general manual Rule 40).
        for did, title, text in self.db.execute(
                "SELECT doc_id, title, text FROM sources WHERE superseded_by IS NULL").fetchall():
            out = extract_stub(title, text, vocabulary)
            for nd in out["nodes"]:
                self.db.execute("INSERT OR IGNORE INTO entities VALUES (?,?,?,'proposed')",
                                (eid(self.project, nd["type"], nd["name"]), nd["name"], nd["type"]))
            type_of = {nd["name"]: nd["type"] for nd in out["nodes"]}
            cluster = {}
            for e in out["edges"]:
                sec = self._section_with(did, e["evidence"])
                if sec is None:                                   # no quote, no edge (Rule 11)
                    self.db.execute("INSERT INTO rejects VALUES (?,?,?,?)", (did, "evidence", e["predicate"], e["evidence"]))
                    continue
                rid = "R" + hashlib.sha1((did + e["source"] + e["predicate"] + e["target"]).encode()).hexdigest()[:6]
                self.db.execute("INSERT OR IGNORE INTO relations VALUES (?,?,?,?,?,?,?,?,?,?,?,'proposed',NULL)",
                                (rid, eid(self.project, type_of[e["source"]], e["source"]),
                                 eid(self.project, type_of[e["target"]], e["target"]), e["predicate"],
                                 json.dumps(e.get("guard")) if e.get("guard") else None,
                                 e.get("valid_from"), e.get("valid_to"), 1.0, did, sec, e["evidence"]))
                cluster.setdefault(e["predicate"], []).append(rid)
                tier = self.db.execute("SELECT tier FROM sources WHERE doc_id=?", (did,)).fetchone()[0]
                # What is this document authoritative FOR? A windowed edge (a substitution)
                # defines its target only - covering the source too would select the
                # delegation memo in every month (02, Part 8). A core instrument defines
                # its subject and applies the role; a satellite applies both.
                if e.get("valid_from"):
                    cover = [(e["target"], "defines")]
                elif type_of[e["target"]] == "PERSON":
                    cover = [(e["source"], "defines"), (e["target"], "defines")]
                else:
                    cover = [(e["source"], "defines" if tier == "core" else "applies"), (e["target"], "applies")]
                for name, role in cover:
                    self.db.execute("INSERT OR IGNORE INTO covers VALUES (?,?,?,?)",
                                    (did, eid(self.project, type_of[name], name), role, 1.0))
            for a in out["aliases"]:
                if a["entity"] in type_of:
                    self.db.execute("INSERT INTO aliases VALUES (?,?,?,'extraction')",
                                    (eid(self.project, type_of[a["entity"]], a["entity"]), a["alias"], a["kind"]))
            for r in out["rejects"]:
                self.db.execute("INSERT INTO rejects VALUES (?,?,?,?)", (did, r["kind"], r["text"], r["sentence"]))
            for pred, rids in cluster.items():                    # one card per (document, predicate)
                ev = self.db.execute("SELECT evidence FROM relations WHERE rel_id=?", (rids[0],)).fetchone()[0]
                cid = self._card("relation_cluster", f"«{title}» dice: «{ev}» ¿Confirmar {len(rids)} hecho(s) «{pred}»?",
                                 {"rel_ids": rids}, promotes=len(rids))
                self.db.execute(f"UPDATE relations SET card_id=? WHERE rel_id IN ({','.join('?' * len(rids))})",  # noqa: S608
                                (cid, *rids))
            n += 1
        # off-list predicate seen often -> vocabulary card
        for text_, cnt in self.db.execute("SELECT text, COUNT(*) FROM rejects WHERE kind='predicate' GROUP BY text"):
            if cnt >= 1:
                self._card("vocabulary", f"Los documentos repiten «{text_}». ¿Añadirlo como relación?", {"predicate": text_}, promotes=0)
        self.db.execute("INSERT INTO progress VALUES (4,?,?,?,?)", (n, n, int((time.perf_counter() - t0) * 1000), "extracted, proposed"))

    def _section_with(self, did, sentence):
        norm = " ".join(sentence.split())
        for sid, text in self.db.execute("SELECT section_id, text FROM sections WHERE doc_id=?", (did,)):
            if norm in " ".join(text.split()):
                return sid
        return None

    # ---- stage 5: cards ---------------------------------------------------- #
    def cards(self):
        return self.db.execute("SELECT card_id, kind, question, promotes FROM cards WHERE status='open' "
                               "ORDER BY leverage DESC, card_id").fetchall()

    def decide(self, card_id, answer: str):
        kind, payload = self.db.execute("SELECT kind, payload_json FROM cards WHERE card_id=?", (card_id,)).fetchone()
        payload = json.loads(payload)
        self.db.execute("UPDATE cards SET status=? WHERE card_id=?", (answer, card_id))
        if answer != "yes":
            if answer == "no" and kind == "relation_cluster":
                self.db.execute(f"UPDATE relations SET status='rejected' WHERE rel_id IN ({','.join('?' * len(payload['rel_ids']))})",  # noqa: S608
                                payload["rel_ids"])
            return
        if kind == "relation_cluster":
            self.db.execute(f"UPDATE relations SET status='approved' WHERE rel_id IN ({','.join('?' * len(payload['rel_ids']))})",  # noqa: S608
                            payload["rel_ids"])
        elif kind == "principal":
            self.db.execute("UPDATE sources SET tier_confirmed=1 WHERE doc_id=?", (payload["doc_id"],))
        elif kind == "tier":
            self.db.execute("UPDATE sources SET tier_confirmed=1 WHERE doc_id=?", (payload["doc_id"],))
        elif kind == "alias":
            self.db.execute("INSERT INTO aliases VALUES (?,?,?,'question')", (payload["entity_id"], payload["alias"], "question"))

    def add_interview_aliases(self, proposal):
        for alias, (type_, name) in proposal["aliases"]:
            self.db.execute("INSERT INTO aliases VALUES (?,?,?,'interview')", (eid(self.project, type_, name), alias, "question"))

    # ---- answering: seed, walk, route, label ------------------------------ #
    def _seed(self, question):
        q = " " + fold(question) + " "
        rows = self.db.execute("SELECT a.entity_id, a.alias, a.kind FROM aliases a UNION ALL SELECT id, name, 'name' FROM entities").fetchall()
        order = {"question": 0, "acronym": 1, "name": 2, "colloquial": 3}
        rows.sort(key=lambda r: (order.get(r[2], 9), -len(r[1])))
        hits, trace = [], []
        for e, alias, kind in rows:
            if f" {fold(alias)} " in q and e not in hits:
                hits.append(e); trace.append((kind, alias))
        if hits:
            return hits, trace
        qv = {v for t in q.split() for v in _variants(t)}
        for e, alias, kind in rows:
            toks = [t for t in fold(alias).split() if t not in STOP and len(t) > 3]
            if toks and sum(1 for t in toks if _variants(t) & qv) / len(toks) >= 0.6 and e not in hits:
                hits.append(e); trace.append((kind, alias + " [aprox.]"))
        return hits, trace

    def _walk(self, seeds, amount, as_of, status, hops=3, max_edges=12):
        reached, contributes, frontier, edges, path = dict.fromkeys(seeds, 0), set(seeds), list(seeds), [], []
        for hop in range(hops):
            if not frontier:
                break
            marks = ",".join("?" * len(frontier))
            rows = self.db.execute(f"""SELECT rel_id, source_id, target_id, predicate, guard_json, valid_from, valid_to,
                                              weight, doc_id, evidence FROM relations
                                       WHERE status=? AND (source_id IN ({marks}) OR target_id IN ({marks}))
                                       ORDER BY weight DESC, rel_id""", (status, *frontier, *frontier)).fetchall()  # noqa: S608
            nxt = []
            for rid, s, t, p, g, vf, vt, w, did, ev in rows:
                keep, resolved = self._guard(g, amount)
                if not keep or not self._in_window(vf, vt, as_of):
                    path.append({"rel_id": rid, "hop": hop + 1, "followed": False, "why": "guard" if not keep else "window"})
                    continue
                forward = s in frontier
                reverse = (not forward) and t in frontier
                if reverse and hop > 0:
                    path.append({"rel_id": rid, "hop": hop + 1, "followed": False, "why": "reverse beyond seed (shared role)"})
                    continue
                edges.append({"rel_id": rid, "s": s, "p": p, "t": t, "hop": hop + 1, "doc_id": did, "evidence": ev,
                              "resolved": resolved, "window": (vf, vt) if vf or vt else None, "weight": w})
                path.append({"rel_id": rid, "hop": hop + 1, "followed": True})
                nid = t if forward else s
                if w > GENERIC_WEIGHT and nid not in reached:
                    reached[nid] = hop + 1; contributes.add(nid); nxt.append(nid)
            frontier = nxt
        edges.sort(key=lambda e: e["hop"] / max(e["weight"], 0.01))
        return edges[:max_edges], contributes, reached, path

    @staticmethod
    def _guard(guard_json, amount):
        if not guard_json:
            return True, True
        resolved = True
        for k, exp in json.loads(guard_json).items():
            if k in ("amount_gt", "amount_lte"):
                if amount is None:
                    resolved = False
                elif k == "amount_gt" and not amount > exp:
                    return False, True
                elif k == "amount_lte" and not amount <= exp:
                    return False, True
            elif k == "currency":
                if amount is None:
                    resolved = False
            else:
                resolved = False
        return True, resolved

    @staticmethod
    def _in_window(vf, vt, as_of):
        if not as_of or (not vf and not vt):
            return True
        return (not vf or as_of >= vf) and (not vt or as_of <= vt)

    def _plan(self, reached, contributes, acl, budget=4000):
        scores = {}
        for ent, depth in reached.items():
            if ent not in contributes:
                continue
            for did, role, conf in self.db.execute("SELECT doc_id, role, confidence FROM covers WHERE entity_id=?", (ent,)):
                tier, group, superseded, cost, title, principal = self.db.execute(
                    "SELECT tier, acl_group, superseded_by, cost, title, principal_id FROM sources WHERE doc_id=?", (did,)).fetchone()
                if superseded or (group != "all" and group not in acl):
                    continue
                sc = ROLE_WEIGHT[role] * conf * TIER_MULT[tier] / (1 + depth)
                if sc > scores.get(did, (0,))[0]:
                    scores[did] = (sc, ent, role, depth, cost, title, principal)
        rows = sorted(scores.items(), key=lambda kv: (-kv[1][0], kv[1][4]))
        chosen, spent = {}, 0
        for did, (sc, ent, role, depth, cost, title, principal) in rows:
            if spent + cost > budget:
                continue
            chosen[did] = {"doc_id": did, "title": title, "because": f"{role} «{self._name(ent)}» (hop {depth})",
                           "cost": cost, "principal": principal, "score": sc}
            spent += cost
        # Order: principals by score, each followed by its in-force satellites - selected
        # ones re-labelled, unselected ones attached if the budget allows (Rule 19; 02 Rule 17).
        kept = []
        for did, d in sorted(((k, v) for k, v in chosen.items() if not v["principal"] or v["principal"] not in chosen),
                             key=lambda kv: -kv[1]["score"]):
            kept.append({k: d[k] for k in ("doc_id", "title", "because", "cost")})
            for sid, stitle, cost in self.db.execute("SELECT doc_id, title, cost FROM sources WHERE principal_id=?", (did,)):
                if sid in chosen:
                    kept.append({"doc_id": sid, "title": stitle, "cost": cost,
                                 "because": f"satellite of «{d['title']}» · {chosen[sid]['because']}"})
                elif spent + cost <= budget:
                    kept.append({"doc_id": sid, "title": stitle, "cost": cost, "because": f"satellite of «{d['title']}»"})
                    spent += cost
        return kept

    def _name(self, e):
        r = self.db.execute("SELECT name FROM entities WHERE id=?", (e,)).fetchone(); return r[0] if r else e

    def _name_doc(self, d):
        return self.db.execute("SELECT title FROM sources WHERE doc_id=?", (d,)).fetchone()[0]

    def answer(self, question, acl=("all",), as_of="today", authority=None):
        """Returns {mode, label, facts, plan, hits, candidates, graph_view, footer}."""
        t0 = time.perf_counter()
        if as_of == "today":
            as_of = extract_date(question, NOW)
        amount = extract_amount(question)
        seeds, trace = self._seed(question)
        authority = authority if authority is not None else bool(re.search(r"quien|quién|autoriza|aprueba|firma|hasta", fold(question) + question.lower()))
        out = {"question": question, "as_of": as_of, "amount": amount, "seeds": seeds, "trace": trace, "facts": [],
               "plan": [], "hits": [], "candidates": [], "path": []}
        if seeds:
            approved, contrib, reached, path = self._walk(seeds, amount, as_of, "approved")
            proposed, contrib_p, reached_p, path_p = self._walk(seeds, amount, as_of, "proposed")
            out["path"] = path + path_p
            if approved:
                out["mode"], out["label"], out["facts"] = "graph", f"grafo · {len(approved)} hechos · aprobados", approved
            elif proposed:
                out["mode"], out["label"], out["facts"] = "graph_proposed", \
                    f"grafo · {len(proposed)} hechos · propuestos — verificar antes de actuar", proposed
            reached_all = {**reached_p, **reached}
            out["plan"] = self._plan(reached_all, contrib | contrib_p, acl)
            if "mode" not in out:
                if out["plan"] and not authority:
                    out["mode"], out["label"] = "plan", f"plan de lectura · {len(out['plan'])} documentos · autoridad aplicada"
                elif out["plan"] and authority:
                    out["mode"], out["label"] = "miss_closed", "no consta ningún hecho aprobado para esta pregunta de autoridad"
            elif out["plan"]:
                out["label"] += f" · plan de lectura · {len(out['plan'])} documentos"
        if "mode" not in out:
            hits = [] if authority and seeds else self.search(question, acl)
            if hits:
                out["mode"], out["label"], out["hits"] = "search", f"búsqueda · {len(hits)} secciones", hits
            else:
                out["mode"], out["candidates"] = ("miss_closed" if authority else "miss"), self._near(question)
                out["label"] = "no consta · temas cercanos: " + "; ".join(out["candidates"]) + " · pregunte al responsable del proyecto"
        out["ms"] = (time.perf_counter() - t0) * 1000
        fired = trace[0][1] if trace else "—"
        out["footer"] = f"{out['label']} · {out['ms']:.0f} ms · fecha {as_of} · alias: {fired}"
        self.db.execute("INSERT INTO question_log VALUES (?,?,?,?,?)",
                        (out["mode"], len(seeds), json.dumps([f["rel_id"] for f in out["facts"]] + [d["doc_id"] for d in out["plan"]]),
                         int(out["ms"]), fold(question) if not seeds else None))
        out["graph_view"] = self.graph_view(out)
        return out

    def _near(self, question, limit=3):
        toks = {t for t in fold(question).split() if t not in STOP and len(t) > 3}
        best = {}
        for name, in self.db.execute("SELECT name FROM entities"):
            ov = toks & set(fold(name).split())
            if ov:
                best[name] = len(ov) / len(toks)
        return [n for n, _ in sorted(best.items(), key=lambda kv: -kv[1])[:limit]]

    # ---- the ego-graph for the visualisation (Part 7) --------------------- #
    def graph_view(self, ans):
        rel_ids = {f["rel_id"] for f in ans["facts"]} | {p["rel_id"] for p in ans["path"]}
        nodes, edges, docs = {}, [], {}
        for rid in rel_ids:
            r = self.db.execute("SELECT source_id, target_id, predicate, guard_json, valid_from, valid_to, doc_id, evidence, status FROM relations WHERE rel_id=?", (rid,)).fetchone()
            if not r:
                continue
            s, t, p, g, vf, vt, did, ev, st = r
            for e in (s, t):
                name, type_ = self.db.execute("SELECT name, type FROM entities WHERE id=?", (e,)).fetchone()
                nodes[e] = {"id": e, "name": name, "type": type_, "seed": e in ans["seeds"]}
            followed = next((x["followed"] for x in ans["path"] if x["rel_id"] == rid), True)
            edges.append({"id": rid, "s": s, "t": t, "predicate": p, "guard": json.loads(g) if g else None,
                          "window": [vf, vt] if vf or vt else None, "doc_id": did, "evidence": ev, "status": st,
                          "followed": followed})
            title, tier, principal = self.db.execute("SELECT title, tier, principal_id FROM sources WHERE doc_id=?", (did,)).fetchone()
            docs[did] = {"id": did, "title": title, "tier": tier, "principal_id": principal, "selected": False}
        for d in ans["plan"]:
            docs.setdefault(d["doc_id"], {"id": d["doc_id"], "title": d["title"], "tier": None, "principal_id": None})
            docs[d["doc_id"]]["selected"] = True
        return {"as_of": ans["as_of"], "params": {"amount": ans["amount"]}, "seeds": ans["seeds"],
                "nodes": list(nodes.values()), "edges": edges, "documents": list(docs.values())}


# --------------------------------------------------------------------------- #
# Self-test
# --------------------------------------------------------------------------- #
ANSWERS = {
    "questions": ["¿Quién autoriza una compra de 12.000 euros?", "¿Quién aprueba una compra de 900 euros?",
                  "¿Quién autoriza una compra en agosto?", "¿Qué penalización hay por retraso?",
                  "¿Quién es el responsable de compras?", "¿Qué dice la enmienda de 2025?",
                  "¿Qué contrato está en vigor?", "¿Quién sustituye a Marta Nieto?",
                  "¿Cuánto se paga por cada día de retraso?", "¿Puedo comprar un portátil de 6.000 euros?"],
    "types": [("POLICY", "una regla que condiciona una compra", "home-grown: el contrato marco la define"),
              ("ROLE", "un puesto que aprueba o sustituye", "schema.org/Role"),
              ("PERSON", "una persona nombrada", "schema.org/Person"),
              ("EVENT", "un hecho que dispara una consecuencia", "schema.org/Event")],
    "predicates": [("requiere_aprobacion_de", "POLICY → ROLE", "la compra necesita la aprobación del rol", "contrato marco §Aprobación", True, False),
                   ("aprobada_por", "POLICY → ROLE", "la compra la aprueba el rol", "contrato marco §Aprobación", True, False),
                   ("ocupado_por", "ROLE → PERSON", "la persona ocupa el puesto", "organigrama", False, True),
                   ("sustituida_por", "PERSON → PERSON", "cubre las funciones durante una ventana", "delegaciones", False, True),
                   ("penalizada_por", "POLICY → EVENT", "el hecho devenga una penalización", "anexo II", False, True)],
    "aliases": [("quien autoriza una compra", ("POLICY", "Compras")), ("puedo comprar", ("POLICY", "Compras")),
                ("compras", ("POLICY", "Compras"))],
    "groups": ["all", "direccion"],
}


def _test():
    ok = True

    def check(label, got, want):
        nonlocal ok
        good = got == want
        ok = ok and good
        print(f"  {'PASS' if good else 'FAIL'}  {label}: {got!r}" + ("" if good else f"  (expected {want!r})"))

    wb = Workbench()
    print("stage 1-2: read and classify (no model)")
    wb.upload(CORPUS, ACL)
    tiers = dict(wb.db.execute("SELECT title, tier FROM sources"))
    check("contract is core", tiers["Contrato marco de suministro 2024 (v4)"], "core")
    check("invoice is peripheral", tiers["Factura 2026-0417 — pedido de material"], "peripheral")
    check("annex is supporting", tiers["Anexo II — Penalizaciones (Contrato marco de suministro 2024)"], "supporting")
    p = wb.db.execute("SELECT s.title FROM sources a JOIN sources s ON s.doc_id=a.principal_id WHERE a.title LIKE 'Anexo II%'").fetchone()
    check("annex linked to its principal", p[0] if p else None, "Contrato marco de suministro 2024 (v4)")
    sup = wb.db.execute("SELECT superseded_by IS NOT NULL FROM sources WHERE title LIKE '%v3, sustituido%'").fetchone()[0]
    check("v3 marked superseded", bool(sup), True)
    check("cards from stage 2 exist (principal)", any(k == "principal" for _, k, _, _ in wb.cards()), True)

    print("\nchat before graph: search + authority")
    a = wb.answer("¿Qué dice la aprobación de compras?", authority=False)
    check("search mode before extraction", a["mode"], "search")
    check("core contract ranks above the letter and the invoice", a["hits"][0][2], doc_id_for(*list(CORPUS.items())[0]))
    check("superseded v3 never returned", any(h[2] == doc_id_for(*list(CORPUS.items())[3]) for h in a["hits"]), False)

    print("\ninterview")
    short = interview({**ANSWERS, "questions": ANSWERS["questions"][:4]})
    check("fewer than ten questions -> search-only", short["ok"], False)
    prop = interview(ANSWERS, model_drafted=True)
    check("held-out third exists", len(prop["held_out"]), 4)
    check("model-drafted items unconfirmed", all(not d["confirmed"] for d in prop["model_drafted"]), True)
    md = vocabulary_md(prop)
    check("vocabulary.md names the blind test", "Held-out questions" in md, True)
    wb.add_interview_aliases(prop)

    print("\nstage 4: extraction with the evidence gate")
    wb.extract_all({"predicates": list(prop["predicates"])})
    check("hallucinated quote dropped", wb.db.execute("SELECT COUNT(*) FROM rejects WHERE kind='evidence'").fetchone()[0], 1)
    check("no entity 'Persona Inventada' in relations",
          wb.db.execute("SELECT COUNT(*) FROM relations r JOIN entities e ON e.id=r.target_id WHERE e.name='Persona Inventada'").fetchone()[0], 0)
    check("off-list predicate in reject log", wb.db.execute("SELECT COUNT(*) FROM rejects WHERE text='corresponde_a'").fetchone()[0] >= 1, True)
    check("all relations proposed", wb.db.execute("SELECT COUNT(*) FROM relations WHERE status!='proposed'").fetchone()[0], 0)

    print("\nanswers are labelled by stage")
    a = wb.answer("¿Quién autoriza una compra de 12.000 euros?")
    check("proposed label before any card", a["mode"], "graph_proposed")
    check("label says verify", "verificar antes de actuar" in a["label"], True)
    cards = wb.cards()
    check("cards ranked by leverage", cards[0][3] >= cards[-1][3], True)
    for cid, kind, q, n in cards:
        if kind == "relation_cluster":
            wb.decide(cid, "yes")
    a = wb.answer("¿Quién autoriza una compra de 12.000 euros?", acl=("all", "direccion"))
    check("approved label after cards", a["mode"], "graph")
    names = [(wb._name(f["s"]), f["p"], wb._name(f["t"])) for f in a["facts"]]
    check("above threshold escalates", ("Compras", "requiere_aprobacion_de", "Responsable de compras") in names, True)
    check("below-threshold branch excluded", ("Compras", "aprobada_por", "Jefe de unidad") in names, False)
    check("no hub leak into penalties branch beyond seed", any(n[1] == "penalizada_por" and n[0] != "Compras" for n in names), False)
    lo = wb.answer("¿Quién aprueba una compra de 900 euros?", acl=("all", "direccion"))
    lo_names = [(wb._name(f["s"]), f["p"], wb._name(f["t"])) for f in lo["facts"]]
    check("below threshold takes local branch", ("Compras", "aprobada_por", "Jefe de unidad") in lo_names, True)

    print("\nwindows, permissions, plan")
    aug = wb.answer("¿Quién autoriza una compra de 12.000 euros en agosto?", acl=("all", "direccion"))
    sep = wb.answer("¿Quién autoriza una compra de 12.000 euros en septiembre?", acl=("all", "direccion"))
    check("substitution present in August", any(f["p"] == "sustituida_por" for f in aug["facts"]), True)
    check("substitution absent in September", any(f["p"] == "sustituida_por" for f in sep["facts"]), False)
    noacl = wb.answer("¿Quién autoriza una compra de 12.000 euros en agosto?", acl=("all",))
    check("restricted delegation doc absent without group", any("Delegaciones" in d["title"] for d in noacl["plan"]), False)
    check("plan puts the contract first", aug["plan"][0]["title"].startswith("Contrato marco de suministro 2024 (v4)"), True)
    check("plan attaches the annex after its principal", any("satellite" in d["because"] for d in aug["plan"]), True)
    check("plan never routes to superseded v3", any("sustituido" in d["title"] for d in aug["plan"]), False)

    print("\nmiss and fail-closed")
    m = wb.answer("¿Cuál es la contraseña del wifi?")
    check("loud miss", m["mode"] in ("miss", "miss_closed"), True)
    check("footer names who to ask", "pregunte" in m["footer"], True)
    fc = wb.answer("¿Quién firma la garantía bancaria?", authority=True)
    check("authority question with no chain fails closed", fc["mode"], "miss_closed")

    print("\nvisualisation parity and rebuild")
    gv = aug["graph_view"]
    check("ego-graph carries exactly the answer's relation ids",
          {e["id"] for e in gv["edges"] if e["followed"] and e["status"] == "approved"} >= {f["rel_id"] for f in aug["facts"]}, True)
    check("ego-graph marks selected documents", {d["id"] for d in gv["documents"] if d.get("selected")} == {d["doc_id"] for d in aug["plan"]}, True)
    check("travel policy (shared Jefe de unidad hub) not in the 900-euro facts",
          any(wb._name(f["s"]) == "Viajes" for f in lo["facts"]), False)
    check("its edge is shown in the ego-graph as not followed (reverse beyond seed)",
          any(not p["followed"] and "reverse" in p.get("why", "") for p in lo["path"]), True)
    decisions = wb.db.execute("SELECT card_id, status FROM cards WHERE status!='open'").fetchall()
    wb2 = Workbench(); wb2.upload(CORPUS, ACL); wb2.add_interview_aliases(prop); wb2.extract_all({"predicates": list(prop["predicates"])})
    for cid, st in decisions:
        wb2.decide(cid, st)
    same = wb.db.execute("SELECT rel_id FROM relations_approved ORDER BY 1").fetchall() == wb2.db.execute("SELECT rel_id FROM relations_approved ORDER BY 1").fetchall()
    check("rebuild reproduces the approved set from card decisions", same, True)
    check("question log keeps text only on a miss",
          wb.db.execute("SELECT COUNT(*) FROM question_log WHERE folded_text IS NOT NULL AND seeds>0").fetchone()[0], 0)

    print("\n" + ("ALL PASS" if ok else "FAILURES ABOVE"))
    return 0 if ok else 1


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    if sys.argv[1:2] == ["demo"]:
        wb = Workbench(); wb.upload(CORPUS, ACL)
        prop = interview(ANSWERS, model_drafted=True); wb.add_interview_aliases(prop)
        print(vocabulary_md(prop)); print()
        wb.extract_all({"predicates": list(prop["predicates"])})
        for cid, kind, q, n in wb.cards()[:4]:
            print(f"[card {cid} · {kind} · promotes {n}] {q}")
        for cid, kind, q, n in wb.cards():
            if kind == "relation_cluster":
                wb.decide(cid, "yes")
        a = wb.answer(" ".join(sys.argv[2:]) or "¿Quién autoriza una compra de 12.000 euros en agosto?", acl=("all", "direccion"))
        print(); print(a["footer"])
        for f in a["facts"]:
            print(f"  {wb._name(f['s'])} --[{f['p']}]--> {wb._name(f['t'])}   ({wb._name_doc(f['doc_id'])})")
        for i, d in enumerate(a["plan"], 1):
            print(f"  {i}. {d['title']} — {d['because']}")
        print(json.dumps(a["graph_view"], ensure_ascii=False)[:400] + " …")
        sys.exit(0)
    sys.exit(_test())
```

```bash
python3 workbench.py          # self-tests
python3 workbench.py demo     # vocabulary proposal, cards, one labelled answer, the ego-graph JSON
```

What is deliberately **not** in this file: the model call (replace `extract_stub`), the meaning leg of the search (add a small multilingual embedder beside the keyword leg, general manual §2.1), the interface, and the renderer. The renderer consumes `graph_view()` unchanged; a reference rendering of the encoding in §7.1, on this same example, is embedded in the executive briefing (`graph-knowledge-bases-briefing.html`, section *Vea el grafo en acción*).

---

## 14. Glossary

**Stage label** — the tag every answer carries naming the stage that produced it: search, reading plan, proposed graph, approved graph, miss.
**Card** — a system-generated yes/no/later question with evidence whose *yes* promotes proposed facts, tiers, links or aliases; the only path to approved.
**Leverage** — how many proposed facts a card's *yes* promotes, weighted by how many questions touched them; the card ranking key.
**Ontology interview** — the six-question conversation that produces `vocabulary.md`; the product form of competency questions and vocabulary derivation.
**Model-drafted vocabulary** — the §3.2 corpus bootstrap offered as a proposal with evidence and uncertainty flags; unconfirmed until the user says so.
**Ego-graph** — the sub-graph around an answer: seeds, chain, selected documents, one ring of context; the default view.
**Replay** — the visualisation's step-through of seed, walk and select for one answer, with date and amount controls.
**Tier** — the closed three-level authority of a document: core, supporting, peripheral.
**Satellite** — a supporting document that modifies a principal instrument without replacing it; attached after it, never instead of it.

---

*Every code block above was executed. Derived from the MIT-licensed `graph-memory-starter` (Glitch Cat Club, read at commit 496a6e9, 2026-09-08) through the general manual: the three-table store, name-derived entity ids, the seed-then-walk shape, hook-style push delivery, the no-quote-no-entry evidence gate and the deferred write path. The staged build, the interview, the cards, the stage labels and the visualisation contract are this manual's own; `00-knowledge-graphs-general-manual.md` §0.4 says which document wins where they disagree.*
