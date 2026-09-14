# Building the SharePoint Document Router

**Instructions for Claude Code.** You are building the knowledge base described below. Read this whole document before writing code. Sections marked **Rule** are constraints on your output.

This manual is self-contained for *this* project and follows `00-knowledge-graphs-general-manual.md`; where the two disagree, §0.4 of that manual says which wins. Every example here is from this project. Do not import **vocabularies or example domains** from elsewhere — the general manual's mechanisms, yes; its example names, never (its Rule 1) **[v1.2]**.

---

## 0. The project

**Pattern B (source routing), Part 2 of the general manual** **[v1.2]**. The output is a reading plan; the agent reads the documents.

**What it is.** A corporate document base in SharePoint. A wiki is generated from those documents; a graph is built over the wiki; a conversational agent walks the graph to decide **which SharePoint documents to open** in order to answer a question, then reads them and answers.

**The critical distinction.** The graph does not answer questions. It is a **router**: it converts a question into a reading plan — which documents, in what order, and why. The agent reads the chosen documents and answers from their contents.

This changes what "correct" means. Success is not a well-formed answer; it is **selecting the right documents**. Measure precision and recall over document selection (Part 9). An agent that reads the right three documents will answer well; an agent that reads the wrong three will answer fluently and wrongly, and no amount of prompt engineering downstream fixes it.

**Why a graph rather than search.** Keyword or vector search over the document base finds documents that *look like the question*. It cannot find the document the question gives no reason to look for — the delegation memo that says who covers the approver this month, the procedure that must happen first, the annex that restricts the rule during a particular window. Those documents share no vocabulary with the question. Following typed relations does find them. That is the entire justification for the graph, and if your corpus has no such cases, do not build one.

**What you are not building.** A prompt-injection layer for a coding assistant, and not an answer-generation layer. Your output is a reading plan.

---

## Table of contents

1. [The routing model](#1-the-routing-model)
2. [Ontology](#2-ontology)
3. [Documents are first-class](#3-documents-are-first-class)
4. [The store](#4-the-store)
5. [Seeding: finding the entry points](#5-seeding-finding-the-entry-points)
6. [Walking: directional discipline](#6-walking-directional-discipline)
7. [Guards: conditions the router evaluates](#7-guards-conditions-the-router-evaluates)
8. [The reading plan](#8-the-reading-plan)
9. [Evaluation](#9-evaluation)
10. [Permissions](#10-permissions)
11. [Precedence and contradictions](#11-precedence-and-contradictions)
12. [Maintenance](#12-maintenance)
13. [Anti-patterns](#13-anti-patterns)
14. [Build order](#14-build-order)
15. [Reference implementation](#15-reference-implementation)

---

## 1. The routing model

```
question
   │
   ├─ 1. extract parameters (amount, date, scope) from the raw text
   ├─ 2. seed: match the question against entity names, aliases, question phrases
   ├─ 3. walk: follow typed relations, applying guards and validity windows
   ├─ 4. score documents by what they cover among the reached entities
   ├─ 5. filter by permission, drop superseded versions
   └─ 6. budget: keep the top documents that fit the reading budget
        ↓
   reading plan → agent opens those documents in SharePoint → answers
```

Every step is deterministic and runs without a model call. Total latency on the test corpus: 1–6 ms.

**Rule 1.** The router never answers and never summarises. It returns document identifiers with a stated reason. If you find yourself putting document *content* into the plan, you have rebuilt injection-based retrieval and lost the reason for having the document base.

**Rule 2.** The plan must state *why* each document was chosen — which entity it covers and at what hop. The agent needs it to decide reading order under pressure, the user needs it for auditability, and you need it to debug selection failures. A plan without reasons is untestable.

**Rule 3.** Fail open. If seeding finds nothing or the graph is unavailable, return an empty plan and let the agent fall back to ordinary search. Graph coverage is always partial; a router that blocks on a miss is worse than no router. The plan is computed **before** the agent's turn (general manual Rule 46); reading the documents it names is the agent's tool use, by design **[v1.2]**.

---

## 2. Ontology

### 2.1 Procedure

1. Collect 20–30 questions the agent is actually asked, in the users' original wording. These are the *competency questions* (general manual §3.1); the agent building the router never authors them, and about a third are held out as a blind test the build is never tuned against **[v1.2]**.
2. Answer five by hand, writing down every document you had to open and why.
3. Recurring nouns become entity types; recurring verbs become predicates.
4. Note especially the documents you opened that the question gave no reason to open. **Those are what the graph exists for** — model the relation that would have led you there.

**Rule 4.** If a question cannot be answered by hand from the document base, the graph will not fix it. That is a documentation gap; report it as such rather than modelling a guess.

**Rule 5.** Keep the predicate list closed, with a fixed direction and a written definition per predicate. Ten to twenty predicates is right for a corporate corpus.

### 2.2 The vocabulary is this project's, not a template

**Rule 6.** No vocabulary in any manual, reference implementation, or example is a starting set. Entity types and predicates are properties of *this* corpus and must be derived from it. If you find yourself reaching for a vocabulary you have seen elsewhere, that is the signal to run the derivation procedure instead. A borrowed vocabulary produces a graph that models someone else's domain and answers this one's questions badly — and because it looks plausible, nobody notices for months. Rule 6 forbids adopting a vocabulary; it does not forbid grounding your own: every entity type and predicate gets a written definition with a source — a public standard where one exists, "home-grown, because…" where not — and that definition travels with every extraction call (general manual §3.4) **[v1.2]**.

**Rule 7.** Structure the vocabulary in two layers.

The **core layer** holds the relations that cross the whole organisation, because those are what form the chains worth having a graph for: approval, role occupancy, substitution, prerequisite, supersession, amendment, scope. Define each one once, with a fixed direction and a written definition.

Each **domain layer** — one per document family: contracts, HR, procurement, minutes — adds five to ten predicates of its own on top.

Do not build one vocabulary per folder: the questions that justify a graph are exactly the ones that cross folders, and with independent vocabularies those edges do not resolve. The failure is silent — the graph looks populated and the chain breaks at the hop you needed. Do not build a single flat vocabulary either: forty predicates covering every domain get applied inconsistently by extraction, and ranking stops distinguishing informative edges from generic ones.

**Rule 8.** A domain may extend the core but must never redefine a core predicate with different semantics. If two areas want the same predicate to mean different things, one of them is modelling wrongly, and finding that out after both are populated is expensive.

**Rule 9.** What genuinely varies per folder is not the predicates but everything around them: aliases (each area's jargon), `covers` roles, document authority ranks, and the mix of document types. Treat those as per-domain from the start.

### 2.3 Bootstrapping the vocabulary from the corpus

The procedure in §2.1 starts from user questions. When there are none yet — a new document family, a first pilot — derive a **proposal** from the corpus instead. This is a legitimate first pass, and its output is a proposal for the client to iterate on, never a committed schema.

1. **Sample, do not scan.** Take 15–25 documents spanning every type present in the folder: the principal instrument, its amendments and annexes, the historical versions, and the operational documents around it. Sampling by type matters more than sampling by volume, because the rare types carry the relations.
2. **Extract candidates with evidence.** For each candidate entity type and predicate, record the frequency, two or three verbatim example sentences, and the documents they came from. A candidate without evidence is a guess.
3. **Cluster synonyms** and choose one canonical term per concept. Record the rest as aliases — they are not noise, they are the seeding surface you will need.
4. **Split into core and domain** (Rule 7). Anything that looks organisation-wide goes to the core; anything specific to this family goes to its domain layer.
5. **Look specifically for document-to-document relations.** In a contractual family these carry most of the routing value and are the least visible: which instrument amends which, which annex belongs to which body, which version supersedes which, which side letter qualifies which clause. Extraction focused on entities alone misses them entirely.
6. **Flag your own uncertainty.** Mark every predicate you inferred but could not evidence twice, and every place where two candidate terms might be the same concept. These are the questions to put to the client.
7. **Emit `vocabulary.md`** — the proposal: entity types with definitions, predicates with directions and definitions, the core/domain split, aliases per term, uncertainties, and the evidence for each. Then stop and present it.

**Rule 10.** The bootstrap output is a proposal, not a schema. Do not populate a graph from an uniterated inferred vocabulary. Present `vocabulary.md`, get it corrected by someone who knows the domain, and only then build. The cost of the ordering is one review cycle; the cost of getting it wrong is re-extracting the corpus.

**Rule 11.** Even with an inferred vocabulary, write the evals before populating. Derive them from the sample: for each candidate chain you found, write the question a user would ask and the documents that should be selected. If you cannot write a plausible question for a predicate, that predicate probably does not earn its place.

### 2.4 Entity identity

Namespace ids as `type:normalised_name`, derived from the fullest form of the name. Aliases carry every short form.

**Rule 12.** Use the fullest form of a name as the node and every short form as an alias. Because identity is name-derived, two spellings of the same thing become two disconnected nodes, and the chain breaks *silently* at exactly the hop you needed. Unlike an external-facing corpus, an internal one is controllable — enforce naming at extraction time.

**Rule 13.** Fail the build on unresolved edge endpoints. An edge whose source or target name does not resolve is a connection that does not exist. Print it, count it, and gate on it — it is the earliest possible warning of a broken chain, and at corporate corpus size a silent skip is invisible.

---

## 3. Documents are first-class

The graph's purpose is to point at documents, so documents need their own table and their own discipline.

**Rule 14.** Key documents by a stable SharePoint identifier, never by path. Paths change when people reorganise folders, and a router whose links rot is worse than no router. Store the path as a mutable attribute for display.

**Rule 15.** Model **what each document is authoritative for**, not merely which entities it mentions. This is the routing table, and it needs a role per link:

| Role | Meaning | Weight |
|---|---|---|
| `defines` | This document is the authority on this entity | 1.0 |
| `applies` | This document applies the rule to a case | 0.6 |
| `mentions` | The entity appears here in passing | 0.25 |

Without roles, a friendly internal guide that mentions a policy outranks the policy itself, because guides are longer and mention more. On the test corpus a practical guide covers the procurement policy as `mentions` at confidence 0.6, and the policy itself as `defines` at 1.0 — so the policy is read first.

**Rule 16.** Record `superseded_by` on documents and never route to a superseded version. Old versions stay in the corpus and stay findable by search; the router's job is to not send the agent to them.

**Rule 17.** Model amendment separately from supersession. They are different relations and conflating them is a common, expensive mistake in contractual corpora. (The reference implementation below models supersession as a column and has no document-to-document relations table; the diagram that follows is the model to build — a `doc_relations(doc_id, related_doc_id, predicate, valid_from, valid_to)` table — not code that ships here **[v1.2]**.)

A superseded document is **dead**: never route to it. An amending document is **alive and partial**: it does not replace the principal instrument, it modifies part of it, and a correct answer usually needs *both*. Annexes and side letters behave the same way.

```
D_principal  --[amended_by]-->  D_amendment_1   (valid_from, valid_to)
D_principal  --[has_annex]-->   D_annex_A
D_v3         --[superseded_by]--> D_v4          (routing filter: drop D_v3)
```

Routing rule that falls out of this: when a principal instrument is selected, **always** attach its in-force amendments and annexes, ordered principal first, and never let an amendment outrank the instrument it modifies on its own. This is precisely the failure where an agent facing a folder of historical versions and addenda reads the addenda and never opens the contract.

**Rule 18.** Give amendments a validity window and filter on it. An amendment that expired, or has not yet taken effect, must not be attached. Without a window, every amendment ever issued is attached forever and the reading budget fills with superseded modifications to a live instrument.

**Rule 19.** Store an approximate reading cost per document. The agent's context is finite, so the plan must be budgeted, and a budget needs costs.

---

## 4. The store

Six tables. The three that differ from a plain knowledge graph — `documents`, `covers`, and the guard columns on `relations` — are what make routing work.

```sql
CREATE TABLE documents (
  doc_id     TEXT PRIMARY KEY,   -- stable SharePoint id, never the path
  title      TEXT,
  path       TEXT,               -- current location; may change
  version    TEXT,
  effective  TEXT,
  superseded_by TEXT,
  acl_group  TEXT,               -- who may read it
  cost       INTEGER             -- approximate tokens to read
);
CREATE TABLE entities (id TEXT PRIMARY KEY, name TEXT, type TEXT, summary TEXT);
CREATE TABLE aliases (entity_id TEXT, alias TEXT, kind TEXT);
CREATE TABLE relations (
  source_id TEXT, target_id TEXT, predicate TEXT,
  guard_json TEXT, valid_from TEXT, valid_to TEXT,
  weight REAL DEFAULT 1.0, doc_id TEXT,
  status TEXT DEFAULT 'proposed',       -- review gate: the router reads approved rows only
  evidence TEXT                         -- verbatim source sentence; re-verified on rebuild
);
-- What each document is authoritative FOR. This is the routing table.
CREATE TABLE covers (
  doc_id TEXT, entity_id TEXT, role TEXT, confidence REAL
  -- role: defines | applies | mentions
);
CREATE INDEX idx_covers ON covers(entity_id, role);
```

**Rule 20.** Every relation carries the `doc_id` it was extracted from. When the router's answer is wrong, the first question is always *which document said that*, and provenance is the only way to answer it. Provenance is at document level because the router's output is the document and the agent reads the whole of it. Where a document is long enough that the agent needs the paragraph, add `section` to `relations` and to `covers`; the general manual's Rule 11 applies then. Every prose-extracted relation also carries its `evidence` sentence, re-verified against the wiki on every rebuild **[v1.2]**.

**[v1.1] Carry the evidence, not only the document.** Add an `evidence` column to `relations` holding the sentence the relation was extracted from, and have the build re-verify it against the document on every rebuild; a relation whose sentence is gone is flagged. This makes the staleness report of Part 12 a query rather than a process, gives the reviewer the sentence beside the edge, and sharpens "which document said that" into "which sentence said that". A relation the model could not evidence with a verbatim quote does not enter the graph. (Adopted from the public `graph-memory-starter` reference, where an index entry with no verifiable quote is dropped at build time.)

**Rule 21.** Generate the graph from the wiki in CI, and generate the wiki from SharePoint. SharePoint is canonical because that is where people edit. If the wiki or the graph can be edited independently, they diverge within weeks and the router sends the agent to documents that no longer say what the graph thinks.

**Rule 21b [v1.2].** Extraction is automated, so the review gate is structural: `relations.status` defaults to `proposed`, the router reads approved rows only, and a bare unfiltered read of `relations` in the routing path is a defect. Mechanical extraction — front matter, `superseded_by`, `covers` rows from an authority register — may be auto-approved; relations extracted from prose stay queued (general manual Rules 54–55). The hand-modelled reference data below is inserted as approved for that reason.

---

## 5. Seeding: finding the entry points

Seeding decides whether the router fires at all, and **a seeding miss is silent** — the plan is empty and the agent quietly falls back to search.

Two passes, in order (the general manual's §7.1 uses the same word; "tier" is kept for the store engine):

**Pass 1 — exact phrase match** against entity names, aliases, and question phrases, longest first, after folding case, accents, and punctuation.

**Rule 22.** Fold accents and punctuation before matching. Users type without accents, without opening question marks, in lower case. An alias table that only matches perfectly-typed Spanish is an alias table that does not fire.

**Pass 2 — token-overlap fallback.** If no phrase matches exactly, seed on aliases where at least 60% of content tokens appear in the question.

Expand both alias tokens and question tokens into plural variants before comparing, applying the same crude expansion to **both** sides — trimming a single trailing `s` turns *declaraciones* into *declaracione* and still misses, because Spanish pluralises consonant-final words with `-es`. Symmetry matters more than linguistic correctness.

This tier exists because of a failure found while testing: an alias reading *"dar de alta un proveedor"* does not match a user asking *"¿cómo doy de alta un proveedor?"*. Conjugation alone broke it, and the miss was silent. The fallback fixed the case without loosening exact matching.

**Rule 23.** Build the alias table from real questions, not from the documents. Documents supply node names; only users supply phrasings. Store a `kind` per alias (`name`, `acronym`, `colloquial`, `question`) and match question phrases first — they are the most specific evidence of intent.

**Rule 24.** Treat the miss log as the alias backlog. Log every question that produced zero seeds; review weekly. That log is the only visibility you have into a failure mode that is otherwise invisible.

---

## 6. Walking: directional discipline

The walk follows typed relations from the seeds to find every entity the question touches. Three bounds — max hops (2–3, and the reference uses 3 so the substitution chain is reachable), the reading budget of Part 8, and the guards of Part 7 as per-edge filters — and one rule that took three failing evals to get right.

**Rule 25.** Forward traversal expands freely. Reverse traversal is a **seed-level privilege**: a node discovered by traversing an edge backwards is recorded but does not expand further, and beyond the seed level it contributes no documents.

Why this matters, from the test corpus. A role node such as *Jefe de unidad* approves several unrelated policies. Asking about a small purchase reaches that role forward, correctly. Without directional discipline, the walk then traverses *backwards* from the role into every other policy that role approves — and the reading plan for a purchase question includes the travel-expenses policy. Two of six eval cases failed exactly this way.

Reverse traversal still earns its place at the seed level, because it answers a real question shape: seeded on a person, you want what they are responsible for. It is expansion *beyond* the seed that leaks.

**Rule 26.** Make low-weight, generic predicates **terminal**: they contribute an edge but do not expand the frontier. Directional discipline alone does not close the leak — a generic predicate traversed *forwards* still walks the plan into an unrelated domain, because weight was only affecting the ranking. Gate expansion on weight as well as on direction. Read the frontier's edges highest weight first and never let a terminal edge *claim* a node, or whether a node expands depends on the order rows happen to be stored **[v1.2]**.

**Rule 27.** A node reached by reverse traversal beyond the seed must contribute no documents, not merely stop expanding. Recording it without gating its contribution leaves the leak in place — a mistake worth naming because it looks fixed when it is not.

---

## 7. Guards: conditions the router evaluates

Corporate rules branch on amount, date, and scope. If those conditions live only as prose inside documents, the router cannot use them: every purchase question retrieves the same documents regardless of amount, and the branch is left to the agent after it has already read the wrong document.

Put conditions on the **relation**, as structured data:

```json
{"predicate": "requiere_aprobacion_de", "guard": {"amount_gt": 5000, "currency": "EUR"}}
{"predicate": "aprobada_por",           "guard": {"amount_lte": 5000, "currency": "EUR"}}
```

Three outcomes:

| Status | Condition | Action |
|---|---|---|
| pass | Every guard key satisfied | Follow the edge |
| fail | Any key contradicted | **Do not follow** — this is how the wrong branch is excluded |
| unresolved | The parameter was not extractable from the question | Follow, and **flag the plan** |

**Rule 28.** An unresolved guard keeps both branches and marks the plan. Dropping loses the answer; picking one silently invents a precondition the user never stated. The plan header should say a parameter is missing so the agent can ask.

**Rule 28b [v1.2].** Numeric and date guards are *permissive* under a missing parameter (unresolved, flagged). **Scope guards are restrictive**: an unstated centre, region or tenant means the default, so a scope-specific edge is out of scope rather than unresolved. A guard key the code does not recognise is `unresolved`, never `pass` — the first version of the reference passed unknown keys silently (general manual Rules 35–36).

**Rule 29.** Extract numeric parameters from the **raw** question string, before any normalisation that touches punctuation, and handle the locale's separators explicitly. In es-ES, `.` groups thousands and `,` is the decimal mark. This is not a detail: fold punctuation first and `40.000` becomes `40 000`, the parser captures `000`, the amount becomes zero, and the router confidently sends the agent to the *below-threshold* branch for a contract eight times over the limit.

**Rule 30.** Unit-test the parameter extractor separately from any routing test. A routing test can pass while carrying a corrupted amount — right for the wrong reason — which is how this bug class survives review. Verified set to start from: `40.000 euros → 40000`, `1.250,50 € → 1250.5`, `€ 15.000 → 15000`, `900 euros → 900`, `el año 2026 fue duro → None`.

---

## 8. The reading plan

Scoring: for each entity reached, each covering document scores `role_weight × confidence ÷ (1 + hop)`. Then drop superseded versions, filter by permission, sort by score with cost as tiebreak, and keep what fits the budget.

Verified output:

```text
## ¿Quién autoriza una compra de 12.000 euros en agosto?

plan de lectura: 4 documentos · 1 ms · ~5000 tokens · importe 12,000 EUR
  1. [D01 v4] Política de contratación menor
     /Policies/contratacion-menor-v4.docx
     porque: defines «Contratación menor» (hop 0)
  2. [D03 v11] Organigrama y responsables
     /HR/organigrama.xlsx
     porque: defines «Responsable de compras» (hop 1)
  3. [D07 v2] Procedimiento de alta de proveedor
     /Procedures/alta-proveedor.docx
     porque: defines «Alta de proveedor» (hop 1)
  4. [D04 v2] Delegaciones y suplencias 2026
     /HR/delegaciones-2026.docx
     porque: defines «Luis Pardo» (hop 3)
```

The fourth document is the point of the whole system. The question mentions August; nothing in it mentions delegation or the approver's name. Search cannot reach that document. The chain — policy → approver role → holder → substitute during August — does, and the agent now reads that the usual approver is covered by someone else that month. Two things make that sentence true rather than merely plausible **[v1.2]**: the walk goes three hops, so the substitute is reached, and D04 is authoritative for the *substitute*, not for the holder — a `covers` row saying D04 "defines Marta Nieto" would put it in every plan that reaches her, in any month, and the first version of this reference did exactly that: the same four documents came back for March, for September and for no date at all, and the eval passed for the wrong reason. Model what each document is authoritative *for* (Rule 15), and assert the absent half (the eval now checks that D04 is not selected in September). The friendly guide D05 is not in the plan because roles rank it below every defining document and the budget then cuts it; raise the budget and it returns, correctly labelled `mentions` — that is the design working, not a suppression to rely on.

**Rule 31.** Render the miss explicitly rather than returning nothing silently:

```
plan de lectura: 0 documentos — el grafo no cubre esta pregunta.
  Buscar en SharePoint o pedir precisión. No responder por inferencia.
```

The agent must be able to distinguish "the router found nothing" from "the router did not run". Under the first reading it should search; under an ambiguous silence it may infer, which is the outcome to prevent. The miss text is an instruction to the agent, not retrieved fact text, so the general manual's Rule 45 does not apply to it. The reference omits two things the general manual asks for on a miss — near-miss candidates (its Rule 43) and the alias kind that fired in the header (its Rule 29); add both in production **[v1.2]**.

---

## 9. Evaluation

**Rule 32.** Evaluate document selection, not answers. Each case names the documents that must be selected and the decoys that must not. This isolates the router from agent variance and turns each failure into a precise diagnostic.

Case shapes to cover, all present in the tested harness:

| Shape | Asserts |
|---|---|
| Threshold above / below | The two amounts select **different** documents; each excludes the other's branch |
| Temporal | The same question at a date inside and outside a delegation window selects different documents |
| Hidden hop | The document the question gives no reason to open is selected |
| Superseded version | The archived version of a policy is never selected |
| Cross-domain leak | A question in one domain does not pull documents from another via a shared role |
| Vocabulary gap | A colloquial or conjugated phrasing seeds correctly |
| Out of scope | An unrelated question selects **nothing** |
| Permission | A restricted document is absent for a user without the group |

Metrics: selection precision (fraction of selected documents that were needed), selection recall (fraction of needed documents that were selected), reading cost per question, and seeding hit rate.

**Rule 33.** Recall is the metric to protect. A missing document produces a confident wrong answer; an extra document costs tokens. Weight your gates accordingly, and treat any recall failure as a build-breaking defect while tolerating moderate precision.

**Rule 34.** Log every routing decision — question id, seeds, selected documents, hops, latency. This tells you which questions get no plan (alias backlog), which documents are never selected (dead weight or a `covers` gap), and whether latency is drifting.

---

## 10. Permissions

The agent reads on behalf of a user, so the router must not point at documents that user cannot open.

**Rule 35.** Filter by permission in the routing query, not after reading. Pointing at an unreadable document produces a confusing failure downstream and leaks the document's existence and title.

**Rule 36.** Normalise the plan header so the document count does not vary observably by permission where that itself is sensitive. A header reading "4 documents" for one user and "2 documents" for another discloses that restricted material exists. Not implemented in the reference below, which prints the real count; the simplest form is a fixed header ("plan de lectura · hasta N documentos") when the corpus carries restricted groups **[v1.2]**.

**Rule 37.** Entity summaries are aggregated across documents, so a summary synthesised partly from a restricted document leaks through to users without access. Either derive summaries only from documents at the lowest sensitivity level, or partition the graph by sensitivity and route against the partition the user may see. This is the least obvious leak in the whole design.

---

## 11. Precedence and contradictions

A corporate corpus contains documents at different levels of authority, and they contradict each other.

**Rule 38.** Rank each document's authority at ingestion — one integer, obvious to whoever knows the corpus. Without it, precedence resolves by an arbitrary proxy: recency, similarity, or insertion order, each wrong some of the time in a way nobody notices.

**Rule 39.** When two documents contradict, route to the higher-ranked one **and** include the lower-ranked one with a note, when budget allows. Colleagues may be following the internal guide, so the agent needs to know it exists and disagrees.

**Rule 40.** Report detected contradictions to whoever owns the documents. Discovering that a practical guide contradicts a current policy is real value delivered beyond answering the question — and it is governance work the graph can surface but cannot fix.

---

## 12. Maintenance

A wrong entry in the routing table is worse than no router: it sends the agent to the wrong document with apparent authority, on every relevant question.

1. **`doc_id` provenance on every relation** — a wrong route is traceable.
2. **Validity windows on relations** that can expire — delegations, temporary procedures.
3. **Generate in CI from the wiki**, one source of truth (Rule 21).
4. **A staleness report** — documents whose content changed since extraction, relations whose window has passed, `covers` entries pointing at documents that no longer exist in SharePoint.
5. **Ownership per document family.**

**Rule 41.** Reconcile against SharePoint on a schedule. Documents get moved, archived, and replaced without anyone telling the graph. A `covers` row pointing at a deleted document is a routing failure waiting for its question.

---

## 13. Anti-patterns

- **Putting document content in the plan.** Rebuilds injection retrieval and discards the document base.
- **Modelling "mentions" as if it were "defines".** A friendly guide outranks the policy.
- **Routing to superseded versions.** The agent reads last year's rule with full confidence.
- **Keying documents by path.** Reorganised folders rot every link.
- **Unbounded plans.** The agent's context fills with tangential documents.
- **Reverse traversal without discipline.** Shared role nodes leak across domains (Part 6).
- **Recording a reverse-reached node but still scoring its documents.** Looks fixed; is not (Rule 27).
- **Conditions as prose only.** Every amount retrieves the same documents.
- **Parsing numbers after folding punctuation.** Silently routes to the wrong threshold branch (Rule 29).
- **Testing routing but not the parser.** The corrupted-amount case passes for the wrong reason.
- **Evaluating answers instead of selection.** You learn that something is wrong, not what.
- **Optimising precision over recall.** Trades a token cost for a wrong answer (Rule 33).
- **Permission filtering after reading.** Leaks titles and existence.
- **Summaries aggregated across sensitivity levels.** Silent content leak (Rule 37).
- **Editing the wiki and the graph independently.** Divergence within weeks.
- **Blocking on a routing miss.** Coverage is partial by construction; always fall back to search.

---

## 14. Build order

1. Collect 20–30 real questions in users' wording; answer five by hand, recording every document opened and why.
2. Identify the documents you opened that the question gave no reason to open. Model the relations that lead there.
3. Fix the closed vocabulary: entity types, predicates with directions, and the three `covers` roles.
4. Rank documents by authority (Rule 38) and record stable ids, versions, supersession, ACL group, and cost.
5. **Write the evals first**, all eight shapes in Part 9, including the parser unit tests. They will fail.
6. Model 15–30 entities and their relations, with guards on every threshold and window from the start.
7. Populate `covers` with roles — this is the routing table and deserves the most care.
8. Build the alias table from step 1, with question phrases; implement both seeding tiers with folding.
9. Implement the walk with directional discipline; implement scoring, permission filtering, supersession, and budget.
10. Run the evals. Expect ontology and `covers` bugs, not code bugs. Do not proceed while recall is below 100%.
11. Wire the agent to the plan; verify it falls back to search on an empty plan.
12. Instrument the routing log; ship narrow with stated scope; grow aliases and `covers` from the miss log.

---

## 15. Reference implementation

Complete, tested router: schema, seeding with both tiers, guarded walk with directional discipline, document scoring, permission filtering, budgeting, and the eval harness. All six eval cases pass; latency 1–6 ms.

```python
"""Graph as a reading router over a document base.

The graph does not answer. It decides which source documents the agent should
open, in what order, and states why. Correctness is therefore measured as
document-selection precision and recall, not as answer quality.
"""
import json
import re
import sqlite3
import sys
import time
import unicodedata
from pathlib import Path

DB = Path(__file__).resolve().parent / "router.db"

SCHEMA = """
CREATE TABLE documents (
  doc_id     TEXT PRIMARY KEY,   -- stable SharePoint id, never the path
  title      TEXT,
  path       TEXT,               -- current location; may change
  version    TEXT,
  effective  TEXT,
  superseded_by TEXT,
  acl_group  TEXT,               -- who may read it
  cost       INTEGER             -- approximate tokens to read
);
CREATE TABLE entities (
  id TEXT PRIMARY KEY, name TEXT, type TEXT, summary TEXT
);
CREATE TABLE aliases (entity_id TEXT, alias TEXT, kind TEXT);
CREATE TABLE relations (
  source_id TEXT, target_id TEXT, predicate TEXT,
  guard_json TEXT, valid_from TEXT, valid_to TEXT,
  weight REAL DEFAULT 1.0, doc_id TEXT,
  status TEXT DEFAULT 'proposed',       -- review gate: the router reads approved rows only
  evidence TEXT                         -- verbatim source sentence; re-verified on rebuild
);
-- What each document is authoritative FOR. This is the routing table.
CREATE TABLE covers (
  doc_id TEXT, entity_id TEXT, role TEXT, confidence REAL
  -- role: defines | applies | mentions
);
CREATE INDEX idx_covers ON covers(entity_id, role);
"""

DOCS = [
    ("D01", "Política de contratación menor", "/Policies/contratacion-menor-v4.docx", "v4", "2026-01-01", None, "all", 1800),
    ("D02", "Política de contratación menor (2024)", "/Policies/archive/contratacion-2024.docx", "v3", "2024-01-01", "D01", "all", 1700),
    ("D03", "Organigrama y responsables", "/HR/organigrama.xlsx", "v11", "2026-06-01", None, "all", 900),
    ("D04", "Delegaciones y suplencias 2026", "/HR/delegaciones-2026.docx", "v2", "2026-01-01", None, "managers", 1200),
    ("D05", "Manual de compras: guía práctica", "/Guides/compras-guia.docx", "v1", "2025-03-01", None, "all", 3400),
    ("D06", "Política de viajes y dietas", "/Policies/viajes.docx", "v6", "2026-02-01", None, "all", 1500),
    ("D07", "Procedimiento de alta de proveedor", "/Procedures/alta-proveedor.docx", "v2", "2025-11-01", None, "all", 1100),
    ("D08", "Normativa de protección de datos", "/Legal/lopd.docx", "v3", "2025-09-01", None, "all", 5200),
    ("D09", "Calendario de cierre contable", "/Finance/cierre-2026.xlsx", "v1", "2026-01-15", None, "finance", 700),
    ("D10", "Acta comité de compras marzo", "/Minutes/comite-2026-03.docx", "v1", "2026-03-20", None, "managers", 2100),
]

ENTITIES = [
    ("POLICY", "Contratación menor", "Umbrales y aprobadores para compras menores"),
    ("POLICY", "Viajes y dietas", "Condiciones de gasto en desplazamientos"),
    ("ROLE", "Responsable de compras", "Aprueba contratación menor por encima del umbral"),
    ("ROLE", "Jefe de unidad", "Aprueba gasto ordinario de su unidad"),
    ("PERSON", "Marta Nieto", "Responsable de compras"),
    ("PERSON", "Luis Pardo", "Suplente de compras durante ausencias"),
    ("PROCESS", "Alta de proveedor", "Requisito previo a cualquier pedido"),
    ("PROCESS", "Cierre contable", "Ventana anual de cierre"),
]

RELATIONS = [
    ("Contratación menor", "requiere_aprobacion_de", "Responsable de compras",
     '{"amount_gt":5000,"currency":"EUR"}', None, None, 1.0, "D01"),
    ("Contratación menor", "aprobada_por", "Jefe de unidad",
     '{"amount_lte":5000,"currency":"EUR"}', None, None, 1.0, "D01"),
    ("Responsable de compras", "ocupado_por", "Marta Nieto", None, None, None, 1.0, "D03"),
    ("Marta Nieto", "sustituida_por", "Luis Pardo", None, "2026-08-01", "2026-08-31", 1.0, "D04"),
    ("Contratación menor", "requiere_previamente", "Alta de proveedor", None, None, None, 0.8, "D07"),
    ("Contratación menor", "restringida_durante", "Cierre contable", None, None, None, 0.5, "D09"),
    ("Viajes y dietas", "aprobada_por", "Jefe de unidad", None, None, None, 1.0, "D06"),
]

COVERS = [
    ("D01", "Contratación menor", "defines", 1.0),
    ("D02", "Contratación menor", "defines", 0.4),      # superseded
    ("D05", "Contratación menor", "mentions", 0.6),     # the friendly guide
    ("D03", "Responsable de compras", "defines", 1.0),
    ("D03", "Jefe de unidad", "defines", 1.0),
    # D04 is authoritative for the SUBSTITUTION, reached only inside its window.
    # It mentions Marta Nieto, but a covers row for her would select D04 in every
    # month; the organigrama (D03) defines her. Model what a document is FOR.
    ("D04", "Luis Pardo", "defines", 1.0),
    ("D07", "Alta de proveedor", "defines", 1.0),
    ("D09", "Cierre contable", "defines", 1.0),
    ("D06", "Viajes y dietas", "defines", 1.0),
    ("D10", "Contratación menor", "mentions", 0.3),
    ("D08", "Alta de proveedor", "mentions", 0.2),
]

ALIASES = [
    ("Contratación menor", "contratación menor", "name"),
    ("Contratación menor", "puedo comprar", "question"),
    ("Contratación menor", "quién autoriza una compra", "question"),
    ("Contratación menor", "comprar un portátil", "question"),
    ("Responsable de compras", "compras", "colloquial"),
    ("Alta de proveedor", "dar de alta un proveedor", "question"),
    ("Viajes y dietas", "dietas", "colloquial"),
    ("Viajes y dietas", "me reembolsan el viaje", "question"),
]

STOP = {"a","al","de","del","el","en","es","la","las","lo","los","me","mi","para","por","que","quien","se","si","su","un","una","y","como","donde","cuando","hay","con"}
GENERIC_WEIGHT = 0.5   # at or below: contributes an edge, does not expand
ROLE_WEIGHT = {"defines": 1.0, "applies": 0.6, "mentions": 0.25}


def _variants(token):
    """Expand a token into forms it might match; applied to BOTH sides.

    Spanish pluralises consonant-final words with '-es', vowel-final with '-s'.
    Trimming one 's' turns 'declaraciones' into 'declaracione' and still misses.
    Symmetric expansion handles both and matters more than being exactly right.
    """
    out = {token}
    if len(token) > 3 and token.endswith("s"):
        out.add(token[:-1])
    if len(token) > 4 and token.endswith("es"):
        out.add(token[:-2])
    return out


def fold(t):
    t = unicodedata.normalize("NFKD", t.lower())
    t = "".join(c for c in t if not unicodedata.combining(c))
    return " ".join(re.sub(r"[^\w\s]", " ", t).split())


def eid(t, n):
    return f"{t.lower()}:{fold(n).replace(' ', '_')}"


def build():
    DB.unlink(missing_ok=True)
    db = sqlite3.connect(DB)
    db.executescript(SCHEMA)
    db.executemany("INSERT INTO documents VALUES (?,?,?,?,?,?,?,?)", DOCS)
    type_of = {n: t for t, n, _ in ENTITIES}
    for t, n, s in ENTITIES:
        db.execute("INSERT INTO entities VALUES (?,?,?,?)", (eid(t, n), n, t, s))
    for s, p, o, g, vf, vt, w, doc in RELATIONS:
        # Hand-modelled reference rows are mechanical, hence approved (Rule 21b).
        db.execute("INSERT INTO relations VALUES (?,?,?,?,?,?,?,?,'approved',NULL)",
                   (eid(type_of[s], s), eid(type_of[o], o), p, g, vf, vt, w, doc))
    for doc, ent, role, conf in COVERS:
        db.execute("INSERT INTO covers VALUES (?,?,?,?)",
                   (doc, eid(type_of[ent], ent), role, conf))
    for ent, alias, kind in ALIASES:
        db.execute("INSERT INTO aliases VALUES (?,?,?)",
                   (eid(type_of[ent], ent), alias, kind))
    db.commit()
    return db


def extract_amount(question):
    """Raw string, es-ES separators. Never parse after punctuation folding."""
    m = (re.search(r"(\d[\d.\s]*(?:,\d+)?)\s*(?:eur\b|euros?\b|€)", question.lower())
         or re.search(r"€\s*(\d[\d.\s]*(?:,\d+)?)", question.lower()))
    if not m:
        return None
    raw = re.sub(r"\s", "", m.group(1)).rstrip(".")
    if "," in raw:
        raw = raw.replace(".", "").replace(",", ".")
    elif re.fullmatch(r"\d{1,3}(\.\d{3})+", raw):
        raw = raw.replace(".", "")
    try:
        v = float(raw)
    except ValueError:
        return None
    return v or None


def guard_ok(guard_json, amount, currency=None, scope=None):
    """(keep, resolved). Numeric/currency guards are permissive when the
    parameter is missing (kept, flagged); scope guards are RESTRICTIVE; an
    unknown key is unresolved, never a silent pass (Rule 28b)."""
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
            if currency is None:
                resolved = False
            elif currency != exp:
                return False, True
        elif k == "scope":
            if scope != exp:                 # unstated scope = default: out of scope
                return False, True
        else:
            resolved = False                 # unknown key: keep, flag
    return True, resolved


def in_window(vf, vt, as_of):
    if not as_of or (not vf and not vt):
        return True
    return (not vf or as_of >= vf) and (not vt or as_of <= vt)


def seed(db, question):
    """Two passes. Exact phrase match first; token-overlap fallback second.

    The fallback exists because users conjugate: an alias reading 'dar de alta un
    proveedor' does not contain 'doy de alta un proveedor'. Exact matching alone
    misses this, silently.
    """
    q = " " + fold(question) + " "
    q_variants = {v for t in q.split() for v in _variants(t)}
    rows = db.execute("""SELECT entity_id, alias, kind FROM aliases
                         UNION ALL SELECT id, name, 'name' FROM entities""").fetchall()
    order = {"question": 0, "acronym": 1, "name": 2, "colloquial": 3}
    rows.sort(key=lambda r: (order.get(r[2], 9), -len(r[1])))
    out, trace = [], []
    for e, alias, kind in rows:
        if f" {fold(alias)} " in q and e not in out:
            out.append(e)
            trace.append((kind, alias, "exact"))
    if out:
        return out, trace
    for e, alias, kind in rows:                      # pass 2: content-token overlap
        tokens = [t for t in fold(alias).split() if t not in STOP and len(t) > 3]
        if not tokens:
            continue
        hits = sum(1 for t in tokens if _variants(t) & q_variants)
        if hits / len(tokens) >= 0.6 and e not in out:
            out.append(e)
            trace.append((kind, alias, "fuzzy"))
    return out, trace


def plan(question, as_of="today", acl=("all",), budget=6000, hops=3, scope=None):
    """Return a reading plan: which documents, why, in what order.

    as_of defaults to today; None means 'history' and returns every window.
    hops=3 so that policy -> role -> holder -> substitute is reachable.
    """
    t0 = time.perf_counter()
    if as_of == "today":
        as_of = time.strftime("%Y-%m-%d")
    db = sqlite3.connect(DB)
    amount = extract_amount(question)
    seeds, trace = seed(db, question)
    if not seeds:
        return {"docs": [], "seeds": [], "trace": [], "amount": amount,
                "ms": (time.perf_counter() - t0) * 1000, "unresolved": False}

    # Walk the graph, respecting guards and validity, to find the entity set
    # the question actually touches. This is what a keyword search cannot do.
    #
    # Directional discipline: a node reached by traversing an edge BACKWARDS is
    # recorded but does not expand further. Without this, a shared role node acts
    # as a hub and the plan bleeds into unrelated policies that merely happen to
    # be approved by the same person.
    reached, frontier, why, unresolved = dict.fromkeys(seeds, 0), list(seeds), {}, False
    contributes = set(seeds)
    for hop in range(hops):
        nxt = []
        marks = ",".join("?" * len(frontier))
        rows = db.execute(f"""
            SELECT source_id, target_id, predicate, guard_json, valid_from,
                   valid_to, weight, doc_id FROM relations
            WHERE status = 'approved'
              AND (source_id IN ({marks}) OR target_id IN ({marks}))
            ORDER BY weight DESC, rowid""",  # noqa: S608
                          (*frontier, *frontier)).fetchall()
        for s, t, p, g, vf, vt, w, doc in rows:
            # The extractor only parses euro amounts (Rule 29): a detected amount is EUR.
            keep, resolved = guard_ok(g, amount, currency="EUR" if amount else None, scope=scope)
            if not keep or not in_window(vf, vt, as_of):
                continue
            unresolved = unresolved or not resolved
            terminal = w <= GENERIC_WEIGHT   # generic predicates do not propagate
            if s in frontier and t not in reached:      # forward: discover target
                why[t] = p
                if not terminal:                        # a terminal edge never CLAIMS the node
                    reached[t] = hop + 1
                    contributes.add(t)
                    nxt.append(t)                           # forward always expands
            if t in frontier and s not in reached:      # backward: discover source
                why[s] = p
                if hop == 0 and not terminal:
                    # Reverse traversal is a seed-level privilege. Deeper reverse
                    # hops answer "what else uses this node", which is a different
                    # question, so they neither expand nor contribute documents.
                    reached[s] = hop + 1
                    contributes.add(s)
                    nxt.append(s)
                elif hop > 0:
                    reached.setdefault(s, hop + 1)      # recorded, never contributes
        frontier = nxt
        if not frontier:
            break

    # Score documents by what they cover among the reached entities.
    scores = {}
    for ent, depth in reached.items():
        if ent not in contributes:
            continue
        for doc, role, conf in db.execute(
                "SELECT doc_id, role, confidence FROM covers WHERE entity_id=?", (ent,)):
            s = ROLE_WEIGHT[role] * conf / (1 + depth)
            if s > scores.get(doc, (0,))[0]:
                scores[doc] = (s, ent, role, depth)

    rows = []
    for doc, (score, ent, role, depth) in scores.items():
        d = db.execute("""SELECT title, path, version, superseded_by, acl_group, cost
                          FROM documents WHERE doc_id=?""", (doc,)).fetchone()
        title, path, version, superseded, group, cost = d
        if superseded:                       # never route to a superseded version
            continue
        if group not in acl and group != "all":
            continue
        name = db.execute("SELECT name FROM entities WHERE id=?", (ent,)).fetchone()[0]
        rows.append({"doc_id": doc, "title": title, "path": path, "version": version,
                     "score": round(score, 3), "because": f"{role} «{name}»",
                     "hop": depth, "cost": cost})

    rows.sort(key=lambda r: (-r["score"], r["cost"]))
    kept, spent = [], 0
    for r in rows:
        if spent + r["cost"] > budget:
            continue
        kept.append(r)
        spent += r["cost"]
    return {"docs": kept, "seeds": seeds, "trace": trace, "amount": amount,
            "ms": (time.perf_counter() - t0) * 1000, "spent": spent,
            "unresolved": unresolved}


def as_text(p):
    if not p["docs"]:
        return ("plan de lectura: 0 documentos — el grafo no cubre esta pregunta.\n"
                "  Buscar en SharePoint o pedir precisión. No responder por inferencia.")
    head = f"plan de lectura: {len(p['docs'])} documentos · {p['ms']:.0f} ms · ~{p['spent']} tokens"
    if p["amount"]:
        head += f" · importe {p['amount']:,.0f} EUR"
    if p["unresolved"]:
        head += " · AVISO: falta un dato para filtrar (importe/fecha)"
    lines = [f"  {i}. [{d['doc_id']} {d['version']}] {d['title']}\n"
             f"     {d['path']}\n"
             f"     porque: {d['because']} (hop {d['hop']})"
             for i, d in enumerate(p["docs"], 1)]
    return head + "\n" + "\n".join(lines)


# (question, must be selected, must NOT be selected, acl groups). Dates are fixed so the
# suite does not depend on the day it runs: 'agosto' inside the delegation window,
# 'septiembre' outside it, everything else on a neutral March date.
MANAGERS = ("all", "managers")
EVALS = [
    ("¿Quién autoriza una compra de 12.000 euros?", {"D01", "D03"}, {"D02", "D04", "D05", "D06"}, MANAGERS),
    ("¿Quién autoriza una compra de 900 euros?", {"D01", "D03"}, {"D02", "D04", "D06"}, MANAGERS),
    ("¿Puedo comprar un portátil de 12.000 euros en agosto?", {"D01", "D03", "D04"}, {"D02"}, MANAGERS),
    ("¿Puedo comprar un portátil de 12.000 euros en septiembre?", {"D01", "D03"}, {"D02", "D04"}, MANAGERS),  # window OUT
    ("¿Puedo comprar un portátil de 12.000 euros en agosto?", {"D01", "D03"}, {"D04"}, ("all",)),         # permission
    ("¿Cómo doy de alta un proveedor?", {"D07"}, {"D02", "D06"}, MANAGERS),
    ("¿Me reembolsan el viaje a Madrid?", {"D06"}, {"D01", "D02"}, MANAGERS),                             # hub leak
    ("¿Cuál es la contraseña del wifi?", set(), {"D01", "D02", "D03"}, MANAGERS),
]
DATES = {"agosto": "2026-08-15", "septiembre": "2026-09-15"}


def run_evals():
    print(f"{'case':<50} {'P':>5} {'R':>5}  missing / leaked")
    ok = True
    for q, must, must_not, acl in EVALS:
        as_of = next((d for k, d in DATES.items() if k in q), "2026-03-15")
        got = {d["doc_id"] for d in plan(q, as_of=as_of, acl=acl)["docs"]}
        missing, leaked = must - got, must_not & got
        prec = len(must & got) / len(got) if got else (1.0 if not must else 0.0)
        rec = len(must & got) / len(must) if must else 1.0
        status = "" if not missing and not leaked else "  <-- FAIL"
        ok = ok and not missing and not leaked
        print(f"{q[:48]:<50} {prec:5.2f} {rec:5.2f}  {sorted(missing)} / {sorted(leaked)}{status}")
    print("\nPASS" if ok else "\nFAIL")
    return 0 if ok else 1


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    build()
    if sys.argv[1:2] == ["eval"]:
        sys.exit(run_evals())
    q = " ".join(sys.argv[1:]) or "¿Quién autoriza una compra de 12.000 euros en agosto?"
    print(f"## {q}\n")
    print(as_text(plan(q, as_of="2026-08-15", acl=("all", "managers"))))
```

Run it:

```bash
python3 router.py                                        # example reading plan
python3 router.py "¿Quién autoriza una compra de 900 euros?"
python3 router.py eval                                   # selection precision/recall
```

---

*Every code block above was executed; the eval suite passes (eight cases, including the window-out and permission shapes added in v1.2), and the failures found along the way are documented as Rules 25–27 (hub leak; expansion gated but not contribution; generic predicates not terminal), Rule 29 (locale parsing), the pass-2 fallback in Part 5 (conjugation), and in v1.2 the August example that passed for the wrong reason (Part 8) and the guard function that passed unknown keys (Rule 28b). Reproduce before trusting. Derived from the MIT-licensed `graph-memory-starter` (Glitch Cat Club, read at commit 496a6e9, 2026-09-08): the three-table store, name-derived entity ids, the seed-then-walk shape, hook delivery, and — in [v1.1] — the no-quote-no-entry evidence gate and the deferred write path. Guards on edges, directional discipline, terminal predicates, two-pass folded seeding, the review gate and every output contract are this family's own; `00-knowledge-graphs-general-manual.md` Appendix D lists the divergences. Where this manual and the general manual disagree, §0.4 of the general manual says which wins.*
