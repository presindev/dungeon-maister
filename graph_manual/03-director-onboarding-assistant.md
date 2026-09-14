# Building the Director Onboarding Assistant

**Instructions for Claude Code.** You are building the knowledge base described below. Read this whole document before writing code. Sections marked **Rule** are constraints on your output.

This manual is self-contained for *this* project and follows `00-knowledge-graphs-general-manual.md`; where the two disagree, §0.4 of that manual says which wins. Every example here is from this project. Do not import **vocabularies or example domains** from elsewhere — the general manual's mechanisms, yes; its example names, never (its Rule 1) **[v1.2]**.

---

## 0. The project

**Pattern A (fact injection), Part 2 of the general manual, composed with a prose layer (its §2.1) routed by question shape (Part 8)** **[v1.2]**.

**What it is.** A conversational assistant over an institutional document base, used by **newly appointed directors of a research centre** during their first weeks. They need to find out what they must do, by when, with whom, and what they are allowed to sign. A wiki is generated from the documents; a graph over it drives retrieval.

**Three properties define every decision below.**

**0.1 The user does not know the vocabulary.** This inverts the usual assumption. A corporate assistant serves employees who know the internal jargon; here the user is structurally new. They have never heard of the unit that processes their declaration, and they do not know that *delegación de firma* is the name of the thing they want. They ask *"¿puedo firmar esto?"*.

**0.2 The deadlines are relative, not absolute.** *Within thirty days of appointment. Forty-five days after taking office. Forty-five days before the fiscal year opens.* The same knowledge base must produce a different calendar for every director, computed from their own dates.

**0.3 A wrong answer harms the user personally.** A director who signs beyond their authority, or misses a statutory declaration, bears the consequence. This inverts the usual helpfulness trade-off.

**Rule 1.** The assistant must be **right or silent**, never approximately helpful. Every design choice below trades coverage for certainty, and that is the correct direction. A documented refusal is a good outcome; a plausible answer is a bad one.

---

## Table of contents

1. [The retrieval model](#1-the-retrieval-model)
2. [Ontology and the store](#2-ontology-and-the-store)
3. [The vocabulary gap](#3-the-vocabulary-gap)
4. [Relative time](#4-relative-time)
5. [Normative precedence](#5-normative-precedence)
6. [Guards](#6-guards)
7. [Refusing well](#7-refusing-well)
8. [What is not a graph question](#8-what-is-not-a-graph-question)
9. [Evaluation](#9-evaluation)
10. [Governance: what to say before starting](#10-governance-what-to-say-before-starting)
11. [Anti-patterns](#11-anti-patterns)
12. [Build order](#12-build-order)
13. [Reference implementation](#13-reference-implementation)

---

## 1. The retrieval model

Deterministic retrieval runs **before** the model is invoked, not as a tool the model calls during its reasoning:

```
question
   ├─ 1. extract parameters (amount, dates) from the raw text
   ├─ 2. seed: match against names, aliases, and question phrases
   ├─ 3. walk: follow typed relations, applying guards and validity
   ├─ 4. resolve anchored deadlines against this user's own dates
   └─ 5. render facts + provenance, or an explicit miss
        ↓
   context assembled → single model call → answer
```

Two properties follow, and both matter here more than in ordinary retrieval.

**Determinism.** The same question yields the same facts, so the system is testable and auditable. A director asking twice gets the same answer, and a wrong answer is reproducible rather than a one-off.

**Completeness by construction.** The walk returns the whole chain, including the hop the question gave no lexical reason to look for. Search-based retrieval stops when the model *feels* informed enough — a judgement that scales with model capability and degrades quietly on a small model or a truncated context. For this use case that judgement must not be in the loop.

**Rule 2.** Never let the model decide when it has retrieved enough. Retrieve deterministically, then answer. If the assistant is built on a framework that expects tool-calling retrieval, put the graph lookup in the pre-processing step, not in the tool list.

**Rule 3.** Fail open on infrastructure errors — an unavailable graph yields an empty result and a stated miss, never a crash and never a blocked turn. But fail **closed** on authority questions (Rule 30): empty is empty, and the model must not fill the gap.

---

## 2. Ontology and the store

### 2.1 Procedure

1. Collect 15–30 real induction questions — from the administration's FAQ, from whoever answers these calls today, from the outgoing director. **In the users' own words.** This is the primary input; the project is not ready to start without it, and the agent building the assistant never authors them. (This is the *competency questions* method popularised by *Ontology Development 101* **[v1.1]**; our own rule, not the source's: hold about a third back as a blind test the build is never tuned against **[v1.2]**.)
2. Answer five by hand, recording every fact used and its source document.
3. Recurring nouns become entity types; recurring verbs become predicates. Close both lists.
4. Note which answers needed three or more facts — those become your trap eval cases.

**Rule 4.** If a question cannot be answered by hand from the document base, the graph will not fix it. That is a documentation gap; report it as such (see Part 10).

**Rule 5.** Derive the vocabulary from this corpus; never adopt one from a manual, a reference implementation, or another project. Entity types and predicates are properties of the documents in front of you. A borrowed vocabulary models someone else's domain and answers this one's questions badly, and because it looks plausible the mismatch surfaces only after the corpus has been extracted against it. Derive the types from these documents; then anchor each definition to a standard or to the norm that defines it — a *Real Decreto* is the best possible definition source for a milestone — so the definition travels unchanged into every extraction call (general manual §3.4) **[v1.2]**.

If a document family in this corpus needs predicates the rest does not, layer them: a small core of organisation-wide relations — approval, role occupancy, substitution, prerequisite, supersession, amendment, scope — plus five to ten domain-specific predicates on top. A domain may extend the core but must never redefine a core predicate with different semantics.

**Rule 6.** Use the fullest form of each name as the node and every short form as an alias. Identity is name-derived, so two spellings become two disconnected nodes and the chain breaks silently at exactly the hop you needed. Fail the build on unresolved edge endpoints — a skipped edge is a connection that does not exist, and it is your earliest warning of a broken chain.

### 2.2 Schema

Standard entities/relations/aliases, plus the three things this corpus needs: guards on relations, anchored milestones, and a normative rank.

```sql
-- Onboarding knowledge base. Extends the general manual's three tables (00 Part 4)
-- with the three things an onboarding corpus needs and a source-code corpus does not:
--   * milestones anchored to a relative event, not an absolute date
--   * normative rank on sources, so contradictions resolve by hierarchy
--   * question phrases as a first-class seeding surface

CREATE TABLE entities (
  id          TEXT PRIMARY KEY,   -- uuid5(type + normalised name)
  name        TEXT,
  type        TEXT,               -- PERSON ROLE UNIT POLICY PROCESS MILESTONE
  description TEXT,
  source_doc  TEXT
);

CREATE TABLE relations (
  source_id  TEXT, target_id TEXT, predicate TEXT, source_doc TEXT,
  guard_json TEXT,                -- structured conditions (Part 6; 00 Part 9)
  valid_from TEXT, valid_to TEXT, -- absolute validity, when it applies
  weight     REAL DEFAULT 1.0,
  status     TEXT DEFAULT 'proposed',  -- review gate (Rule 8b): the retriever reads approved rows only
  evidence   TEXT                 -- verbatim source sentence; re-verified on rebuild
);

CREATE TABLE aliases (
  entity_id TEXT,
  alias     TEXT,
  kind      TEXT     -- name | acronym | colloquial | question
);

-- The onboarding-specific table. A deadline the new director must meet is not
-- an absolute date: it is an offset from an event in their own appointment.
CREATE TABLE milestones (
  id           TEXT PRIMARY KEY,
  name         TEXT,
  anchor       TEXT,      -- appointment | possession | fiscal_year_start
  offset_days  INTEGER,   -- signed: -45 means 45 days before the anchor
  window_days  INTEGER,   -- tolerance either side, 0 = hard deadline
  owner_role   TEXT,      -- who the director deals with
  blocking     INTEGER,   -- 1 = other milestones cannot proceed until done
  source_doc   TEXT,
  norm_rank    INTEGER    -- see norms below; lower wins
);

CREATE TABLE milestone_deps (
  milestone_id TEXT, depends_on TEXT
);

-- Normative hierarchy. This is what makes a contradiction resolvable instead of
-- a coin flip. Rank is domain policy, written down once, in data.
CREATE TABLE norms (
  rank      INTEGER PRIMARY KEY,
  kind      TEXT,
  label     TEXT
);
INSERT INTO norms VALUES
  (1, 'ley',                'Ley / norma con rango de ley'),
  (2, 'real_decreto',       'Real Decreto'),
  (3, 'orden_ministerial',  'Orden ministerial'),
  (4, 'estatuto',           'Estatuto del organismo'),
  (5, 'reglamento_interno', 'Reglamento interno'),
  (6, 'instruccion',        'Instrucción de Gerencia'),
  (7, 'nota_interna',       'Nota o guía interna');

CREATE INDEX idx_alias_kind ON aliases(kind);
CREATE INDEX idx_ms_anchor  ON milestones(anchor, offset_days);
```

**Rule 7.** Every fact carries its source reference (Rule 10), and provenance travels into every answer. It is what lets a director verify before acting, what lets you find the fact to update, and what stops the assistant becoming an unfalsifiable oracle.

### 2.3 The documents are canonical

The chain is **documents → wiki → graph**, and only the first link is authoritative. The documents are where the institution legislates and where people edit; the wiki and the graph are *derivations*. Getting this backwards is the most expensive mistake available in this project, because a graph that drifts from the documents does not fail loudly — it answers confidently from a rule that no longer exists, with a citation to the document that no longer says it.

**Rule 8.** Generate the wiki from the documents and the graph from the wiki, in CI. Nobody hand-edits the wiki or the graph. If either can be edited independently, they diverge within weeks and the assistant becomes a confident liar with citations.

**Rule 8b [v1.2].** Extraction is automated, so the review gate is structural: `relations.status` defaults to `proposed`, the retriever reads approved rows only, and a bare unfiltered read of `relations` in the read path is a defect. Mechanical extraction (the `norms` rank, milestone offsets copied from a Real Decreto's own text) may be auto-approved; relations extracted from prose stay queued until a person confirms them — on a question where §0.3 says a wrong answer harms the director, an unreviewed extracted relation served with a citation is the worst available outcome (general manual Rules 54–55).

**Rule 9.** Version the extraction output and the schema; treat the database as disposable and rebuildable. Never commit the built database. You will re-extract repeatedly as the vocabulary improves, and a rebuildable index in version control is a merge conflict waiting to happen.

**Rule 10.** Anchor provenance to a stable document identifier plus a section anchor, never to a file path or a line number. Paths change when folders are reorganised and line numbers change on every edit, so a citation built on either rots silently. The director needs to land on the paragraph, not on the file. The stored form is `<doc_id>#<section>` — for example `RGF-2021#4.2`, where `doc_id` is the institution's own document identifier recorded in step 2 of Part 12. In the synthetic corpus of the reference implementation below, the wiki slug (`reglamento-firma.md`) stands in for the stable identifier and section anchors are omitted; a production build must carry both **[v1.2]**.

**Rule 11.** Every answer carries the document reference, and for statutory obligations the assistant should say *where to verify*, not only *what the rule is*. Given §0.3, the assistant's job on a high-stakes question is to get the director to the authoritative paragraph. Treat the citation as part of the answer, not as a footnote.

This also bounds what the graph is for. The graph holds the **relations** — who approves what, above which threshold, who covers whom, by when — because those are what no single document states and what search cannot chain. The documents hold the text, the nuance, and the legal force. When a question needs the nuance rather than the relation, route to the document (Part 8).

---

## 3. The vocabulary gap

This is the dominant failure mode of this project, and it fails **silently**.

| What they ask | What the graph calls it |
|---|---|
| ¿A quién rindo cuentas? | Vicepresidencia de Organización |
| ¿Puedo firmar esto? | Delegación de firma |
| ¿Qué papeles tengo que presentar? | Declaración de bienes y actividades |
| ¿Cuándo se cierra mi presupuesto? | Aprobación del presupuesto anual |
| ¿Cuándo empiezo oficialmente? | Toma de posesión |

Not one names an entity. Seeded on entity names alone, every one returns zero facts, and the user concludes the assistant is useless — which is the correct conclusion about a system that holds the answer and cannot find it.

**Rule 12.** Build the alias table from the users' questions, not from the documents. Documents supply node names; only users supply phrasings. Ship with at least one question-phrase alias per entity a first-week user could plausibly need.

**Rule 13.** Store a `kind` per alias — `name`, `acronym`, `colloquial`, `question` — and match question phrases **first**. They are the most specific evidence of intent: *"hasta cuánto puedo firmar"* identifies the policy more precisely than the bare word *firma* appearing anywhere in a sentence.

**Rule 14.** Seed in two passes. Exact phrase match first; when it finds nothing, fall back to token overlap against aliases, expanding both alias tokens and question tokens into plural variants before comparing. Users conjugate and pluralise — an alias reading *declaración de bienes* does not contain *declaraciones de bienes* — and the miss is silent.

Apply the same crude expansion to **both** sides. An early version trimmed one trailing `s`, which turns *declaraciones* into *declaracione* and still misses, because Spanish pluralises consonant-final words with `-es`. Symmetry matters more than linguistic correctness: an imperfect transform applied to both sides beats a clever one applied to one.

**Rule 15.** Make low-weight, generic predicates **terminal**: they contribute a fact but do not expand the frontier. Weighting only the ranking is not enough — the walk still steps through them into unrelated neighbourhoods one hop later.

**Rule 15b [v1.2].** Forward traversal expands freely. Reverse traversal is a **seed-level privilege**: a node discovered by walking an edge backwards beyond the seed is recorded but neither expands nor contributes a fact. `Gerente del centro` and `Secretaría General` are shared hubs in this corpus — one is approver, milestone owner twice and role holder — so without this rule a question about signing returns every obligation those roles touch, and a question about the reporting line returns the signing policy. Both leaks were reproduced on the reference data before v1.2. Gate contribution, not only expansion: recording the node while still emitting its facts looks fixed and is not (general manual Rules 31–32; router Rules 25–27).

**Rule 15c [v1.2].** Apply the relation's validity window per edge, against the session date. An expired delegation returned as current is the plausible-wrong output Rule 1 forbids (general manual Rule 20).

**Rule 16.** Fold accents and punctuation before matching. Users type *"a quien rindo cuentas"* without accents, without the opening `¿`, in lower case. One line of code, and the difference between a working and a non-working system in Spanish.

**Rule 17.** Report which alias kind fired. Verified header:

```
memoria: 4 hechos en 1 ms · entrada por question: «a quién rindo cuentas» → Vicepresidencia de Organización
```

Two benefits. The user sees their colloquial phrasing mapped to an institutional concept — which is itself onboarding, they learn the vocabulary from the answer. And you learn what share of traffic arrives via question phrases, which tells you whether Rule 12 is working.

**Rule 18.** Treat the miss log as the alias backlog. Seeding misses are silent by construction, so the log is your only visibility. Review it weekly for the first quarter; that is where the real vocabulary arrives.

---

## 4. Relative time

### 4.1 Why validity windows are not enough

A relation can carry `valid_from`/`valid_to` — absolute dates bounding when a rule is in force. Necessary, and insufficient. *"The declaration is due within ninety days of appointment"* is not a validity window; it is an **offset from an event in this user's own history**. The rule is permanently in force; the deadline is personal.

| Axis | Meaning | Stored as |
|---|---|---|
| Validity | When the rule applies at all | `valid_from` / `valid_to` on the relation |
| Anchored deadline | When *this user* must act | `anchor` + `offset_days` on the milestone |

### 4.2 Design points

- **`window_days` separates a statutory deadline from guidance.** Zero means a hard legal deadline; non-zero means administrative tolerance. **Rule 19.** Never render a statutory deadline and a soft target in the same visual register — conflating them makes the assistant either alarmist or dangerously relaxed.
- **`blocking` plus dependencies make ordering a graph.** A signature delegation cannot be requested before taking office. A list of dates cannot express that; a dependency edge can, and the assistant can then say *what must happen first*.
- **`anchor` names an event, not a date.**

**Rule 20.** Anchor dates live in the session, never in the graph. They are personal data, they differ per user, and storing them makes the knowledge base single-tenant and turns it into a personnel file.

**Rule 21.** An undeterminable date degrades to a stated question, never an estimate. If the director has not taken office, every possession-anchored deadline is unknown, and the correct output says so:

```
  [?]        Solicitud de delegación de firma: +15 días respecto a «possession», fecha aún no determinable — preguntar al usuario (reglamento-firma.md)
```

Estimating "probably late September" is exactly the plausible-but-wrong output Rule 1 forbids.

**Rule 22.** Compute status against today and label it — overdue, due now, upcoming. A director in week three does not want a policy summary; they want to know what is already late. Render the **absolute computed date**, not "in two weeks", so the text stays true if a conversation is resumed later.

### 4.3 Verified output

Same knowledge base, one director appointed 2026-06-01 who took office 2026-06-21, evaluated 2026-08-19:

```text
Calendario derivado del nombramiento (2026-06-01) · hoy 2026-08-19

  [VENCIDO] 2026-06-21 (plazo fijo)  Toma de posesión — ante Secretaría General (estatuto-csic.md)
  [VENCIDO] 2026-07-06 ±5d  Solicitud de delegación de firma — ante Gerente del centro · requiere antes: Toma de posesión (reglamento-firma.md)
  [AHORA]   2026-08-05 ±15d  Constitución de la Junta de Instituto — ante Secretaría General · requiere antes: Toma de posesión (reglamento-junta.md)
  [AHORA]   2026-08-30 (plazo fijo)  Declaración de bienes y actividades — ante Secretaría General · requiere antes: Toma de posesión (rd-declaraciones.md)
  [  ]      2026-10-19 ±30d  Plan de actuación del centro — ante Vicepresidencia de Organización · requiere antes: Constitución de la Junta de Instituto (guia-planes.md)
  [  ]      2026-11-17 ±10d  Propuesta de presupuesto del centro — ante Gerente del centro (instruccion-presupuesto.md)

  CONFLICTO en «Declaración de bienes y actividades»: prevalece +90 días según
  Real Decreto (rd-declaraciones.md); una fuente de rango inferior indica +30 días
  (guia-bienvenida.md). Verificar antes de actuar.
```

For a director appointed the day before, with no possession date, four of six milestones correctly report as undeterminable rather than being estimated.

---

## 5. Normative precedence

An institutional corpus has a normative hierarchy, and documents at different levels contradict each other. A welcome guide says thirty days; a Real Decreto says ninety. Both are in the corpus, both describe the same obligation, and the guide is the friendlier, more readable document — so a similarity score, a recency heuristic, or plain document order may well prefer it.

Encode the hierarchy as data (see the `norms` table in §2.2).

**Rule 23.** Rank every source document at ingestion. One integer per document, obvious to whoever knows the corpus, and the only thing that makes a contradiction resolvable rather than arbitrary. Without it, precedence resolves by a proxy that is wrong some of the time in a way nobody notices.

**Rule 24.** Surface the losing side; never silently drop it. The director may need to know the internal guide is out of step, because their colleagues are following it. And an assistant that shows the conflict is auditable, while one that resolves it invisibly is asking to be trusted on precisely the question where it should be showing its work.

**Rule 25.** Report detected conflicts to whoever owns the documents. Discovering that the welcome guide contradicts a Real Decreto is real value delivered beyond answering the question.

---

## 6. Guards

Signing thresholds, entry into force, scope by centre, delegation windows — this corpus is built from conditional rules, so conditions must be structured data on the relation, not prose inside a document.

With conditions in prose, *"¿puedo firmar un contrato de 40.000 euros?"* and *"¿puedo firmar uno de 8.000?"* retrieve identical facts and the model does the comparison. Sometimes correctly. On a smaller model, with a truncated context, not — and the failure is a director signing beyond their authority.

With guards on the relations, retrieval itself differs. Verified against the Part 13 corpus (the second and third facts are forward expansions from the reached role; before v1.2 the walk also returned facts about the budget proposal through the shared `Gerente del centro` hub, and the header count did not match the listed facts) **[v1.2]**:

```
## ¿Puedo firmar un contrato de 40.000 euros?
memoria: 2 hechos en 1 ms · importe detectado: 40,000 EUR · entrada por question: «puedo firmar» → Delegación de firma

  Delegación de firma --[requiere_aprobacion_de]--> Gerente del centro   (reglamento-firma.md)
  Gerente del centro --[ocupado_por]--> Elena Ruiz   (organigrama.md)

## ¿Puedo firmar un contrato de 8.000 euros?
memoria: 3 hechos en 1 ms · importe detectado: 8,000 EUR · entrada por question: «puedo firmar» → Delegación de firma

  Delegación de firma --[ejercida_por]--> Director de centro   (reglamento-firma.md)
  Director de centro --[rinde_cuentas_a]--> Vicepresidencia de Organización   (estatuto-csic.md)
  Director de centro --[nombrado_por]--> Vicepresidencia de Organización   (estatuto-csic.md)
```

The €40.000 answer arrives with the name of the person to ask. That is what an onboarding assistant is for.

### The locale bug

The first working version of this code returned the **wrong branch** for €40.000: it said the director could sign it themselves. Two correct-looking decisions interacted. Folding strips punctuation so accents and `¿` do not break matching (Rule 16); the amount was then extracted from the folded string. `40.000` became `40 000`, the regex captured `000`, the amount became `0`, and `0 > 15000` is false — so the guard suppressed the Gerencia branch. The system confidently authorised a contract nearly three times over the threshold.

Worse: the €8.000 case *passed* while carrying the same corrupted amount. **Right for the wrong reason** — which is how this class of bug survives review.

**Rule 26.** Extract numeric parameters from the **raw** string, before any normalisation that touches punctuation, and handle es-ES separators explicitly: `.` groups thousands, `,` is the decimal mark.

**Rule 27.** Unit-test the parameter extractor as a standalone function, separately from any retrieval test. Verified set: `40.000 euros → 40000`, `1.250,50 € → 1250.5`, `€ 15.000 → 15000`, `900 euros → 900`, `el año 2026 fue duro → None`.

**Rule 28.** When the parameter is absent, keep both branches and flag them. Verified: *"hasta cuánto puedo firmar"* returns both approval paths marked `[condición sin resolver: falta el importe]`, letting the assistant state the rule and its threshold, or ask. Silently choosing a branch is the failure Rule 1 exists to prevent.

**Rule 28b [v1.2].** Numeric and date guards are *permissive* under a missing parameter (unresolved, flagged). **Scope guards are restrictive**: an unstated centre means the default, so a centre-specific edge is out of scope rather than unresolved. A guard key the code does not recognise is `unresolved`, never `pass` (general manual Rules 35–36).

---

## 7. Refusing well

Coverage of a hand-modelled institutional graph is partial by construction, and a first-week user cannot tell a gap from an answer. The miss must therefore be explicit, must not invite inference, and should still be useful:

```
memoria: 0 hechos (la base de conocimiento no cubre esta pregunta)
  quizá se refiere a: Director de centro («Director de centro»); Gerente del centro («Gerente del centro»); Plan de actuación del centro («Plan de actuación del centro»)
  No hay respuesta en la base documental. No inferir.
```

Three components, each load-bearing:

- **The explicit zero**, so absence is unambiguous. Silence lets the model read "no facts injected" as "no facts exist to constrain me".
- **Near-miss candidates** by token overlap, so the user gets a route forward and incidentally learns vocabulary. No model, no embeddings, one pass over the alias table.
- **An instruction not to infer.** The one place this project permits imperative text in retrieved context, because the alternative — a model filling a governance gap from general knowledge about Spanish public administration — is the worst outcome available. Keep it short and factual in tone.

**Rule 29.** On a miss, name the unit to ask rather than apologising. *"No consta en la base documental; esto lo tramita Secretaría General"* is worth more to a new director than a paragraph of regret. Model a fallback contact per topic area for exactly this.

**Rule 30.** Never let semantic search paper over a graph miss on an authority question. If the graph holds no approval chain for a question about who signs something, a plausible paragraph from a handbook is more dangerous than nothing, because it reads like an answer. Authority questions fail closed. This is the scoped exception to Rule 50 of the general manual: it applies only to questions routed to the graph by shape (Part 8), never gates the model's tools on prose questions, and never applies to a graph that was not consulted **[v1.2]**.

---

## 8. What is not a graph question

Much of onboarding is prose: how the procurement portal works, why the centre has two budget lines, what a committee actually does. Those are semantic-search questions, and they will carry **more traffic than the graph**, because a new director asks far more "how does this work" than "who signs this".

Route by shape, and make the routing visible:

| Question shape | Route to | Failure mode if misrouted |
|---|---|---|
| Who signs / who approves / to whom do I report | Graph, guarded | A plausible paragraph read as authority |
| By when must I / what is due | Milestones, anchored | An absolute date that is not this user's |
| How does X work / why is X like this | Semantic search over the wiki | Empty graph result read as "does not exist" |
| Where is the form for X | Document lookup | — |

For the semantic layer, three techniques that transfer well: chunk on the document's own headings rather than fixed windows, carry a source label into the chunk text itself, and merge a keyword leg and an embedding leg by rank fusion rather than by blending scores.

**Rule 31.** Route between graph and semantic search; never blend their scores. Graph nearness and cosine similarity are not on the same scale, and a fused score silently lets a plausible paragraph outrank an exact rule. Fusing *within* the semantic layer is different and fine — both legs rank the same chunks.

**Rule 32.** Tell the user which mode answered, and cite. *"Según el Real Decreto…"* versus *"En la guía interna se describe…"* is not stylistic; it tells a director how much weight to put on it before acting.

---

## 9. Evaluation

**Rule 33.** Assert on fact identifiers, not on answer text. This isolates retrieval from model variance and makes each failure a precise diagnostic. Each case names the facts that must be present — the full chain, including the hop the wording never hints at — and the decoys that must be absent.

| Case shape | Asserts |
|---|---|
| **Vocabulary gap** | A colloquial phrasing naming no entity seeds correctly. One per entity a first-week user needs — the highest-value eval here |
| **Accent and punctuation** | The same question without accents, without `¿`, lower case, seeds identically |
| **Threshold branch** | Above and below the limit return **different** facts |
| **Parameter parsing** | The extractor as a unit test on locale inputs |
| **Anchor unknown** | A missing anchor yields a stated question, not a date |
| **Normative conflict** | The higher-ranked source prevails **and** the loser is surfaced |
| **Authority miss** | An out-of-scope authority question returns zero facts, not a paragraph — run against the routed system, not the graph alone |
| **Cross-domain leak** **[v1.2]** | A question about signing pulls no budget or Junta facts through `Gerente del centro`; a question about the reporting line pulls no signing facts |
| **Window out** **[v1.2]** | The same delegation question on a date outside the window returns no delegation fact |

**Rule 34.** Seed the eval suite from real induction questions before writing code, and keep adding from the miss log. In this project the eval suite and the alias table grow from the same source, so a failing eval usually tells you which alias to add.

**Rule 35.** Test with at least two synthetic directors on different dates, one of whom has not yet taken office. A single test user hides every anchor bug.

---

## 10. Governance: what to say before starting

Say this at proposal stage, not after the first red eval.

**10.1 The graph exposes contradictions; it does not fix them.** When the welcome guide contradicts a Real Decreto, the assistant surfaces it. That is the system working. But someone must decide which document changes, and that is documentary governance, not retrieval. Budget it, name an owner per document family, or conflicts accumulate and get blamed on the assistant.

**10.2 Coverage will be partial and should be stated to users.** An assistant that says *"cubro nombramiento, firma, presupuesto y órganos colegiados; para lo demás pregunta a Gerencia"* is trusted correctly. One presenting itself as complete is trusted incorrectly, and a first-week user cannot calibrate.

**10.3 Anchor dates are personal data.** They live in the session (Rule 20). Decide who may see whose calendar before building.

**10.4 Document ranking is a prerequisite and it is the institution's job.** One integer per document (Rule 23). Nobody outside can supply it, and without it precedence is arbitrary.

**10.5 Documents change without telling the graph.** Re-extraction must run on a schedule and on document change, and a staleness report should flag facts whose source document was modified since extraction, and citations pointing at sections that no longer exist. Name an owner per document family who is notified.

**10.6 The first weeks of logs are the real specification.** Ship narrow, read the miss log, expand. The alias table you launch with is a hypothesis about how directors speak; the log is the evidence.

**10.7 [v1.1] The graph is cheap to run and expensive to be right.** Its running cost is milliseconds and a few hundred tokens per question. Its real cost is the people in §10.1 and §10.4: someone who ranks the documents, someone who owns each family, someone who reviews what extraction proposes. A model can do the extraction; it cannot own what is true. Put those roles in the proposal as named line items, because a graph nobody owns degrades into a confident liar with citations, and the director who acts on it bears the consequence (§0.3).

---

## 11. Anti-patterns

- **Hand-editing the wiki or the graph.** Divergence from the documents within weeks, and the failure is silent.
- **Committing the built database.** Merge conflicts in a rebuildable artefact.
- **Citing by path or line number.** Every reorganisation or edit rots the citation.
- **Answering a statutory question without saying where to verify it.**
- **Seeding on entity names only.** The system holds the answer and cannot find it, silently, for the users least able to diagnose it.
- **Alias tables built from documents rather than questions.** Synonyms nobody types.
- **Matching without folding accents and punctuation.** The alias table does not fire in Spanish.
- **Extracting numbers after normalising punctuation.** `40.000` becomes `0` and the wrong approval branch is returned, confidently.
- **Testing retrieval but not the parameter parser.** The corrupted-amount case passes for the wrong reason.
- **Absolute dates for anchored deadlines.** Correct for one director, wrong for everyone else.
- **Estimating an undeterminable date.** Exactly the plausible-wrong output this project must not produce.
- **Anchor dates in the graph.** Single-tenant knowledge base and a personnel file in one.
- **Statutory deadlines and soft targets rendered alike.** Alarmist or dangerously relaxed.
- **Unranked source documents.** Precedence resolves by an arbitrary proxy nobody audits.
- **Silently resolving a normative conflict.** Hides its work on the one question where it should show it.
- **Conditions as prose on a corpus of thresholds.** The threshold and window cases cannot pass.
- **Semantic search covering for a graph miss on an authority question.** A plausible paragraph read as authorisation.
- **A bare "no lo sé".** Useless to a new director; name the unit that handles it.
- **Letting the model decide when it has retrieved enough.** Reintroduces the judgement this design removes.
- **Presenting the assistant as complete.** Removes the user's ability to calibrate.

---

## 12. Build order

1. Collect real induction questions in users' own words. The project is not ready to start without them.
2. Rank the source documents normatively, one integer each, and record a stable identifier per document.
3. Set up the generation pipeline first: documents → wiki → graph, rebuilt in CI, database gitignored (Rules 8–9), with the review gate in the schema (Rule 8b).
4. Fix the closed vocabulary: entity types, predicates, and the milestone anchors this corpus uses.
5. **Write the evals first**, all seven shapes in Part 9, including the parser unit tests. They will fail.
6. Model 10–20 entities and their relations, with guards on every threshold from the start.
7. Load the milestones with anchors, offsets, windows, blocking flags, and dependencies.
8. Build the alias table from step 1, with question phrases, at least one per entity.
9. Implement seeding with folding and the near-miss path; unit-test the parameter parser separately.
10. Implement anchor resolution; test with two synthetic directors, one without a possession date.
11. Run the conflict detector; route what it finds to the document owners.
12. Add the semantic layer and routing, with authority questions failing closed.
13. Ship narrow with stated scope; instrument the miss log.
14. Review the miss log weekly for the first quarter; grow aliases and facts from it, not from imagination.

---

## 13. Reference implementation

**[v1.2] The synthetic corpus behind the verified outputs.** Before v1.2 the two scripts below read `onboarding.db` and nothing in this document built it, so the outputs could not be reproduced by a reader. This builder is the data: ten entities, ten relations, eight aliases, seven milestone rows (offsets back-solved from §4.3) and four dependencies. Every row is synthetic and stands in for a real corpus; the wiki slugs stand in for stable identifiers (Rule 10).

```python
"""Build onboarding.db: the synthetic corpus behind Parts 4-7. Run first.

Deterministic: same rows, same ids (uuid5 of type + folded name). Hand-modelled
rows are inserted as approved (Rule 8b); a production build would extract them
from the wiki with evidence quotes and queue prose relations for review.
"""
import re
import sqlite3
import sys
import unicodedata
import uuid
from pathlib import Path

DB = Path(__file__).resolve().parent / "onboarding.db"

SCHEMA = """
CREATE TABLE entities (id TEXT PRIMARY KEY, name TEXT, type TEXT, description TEXT, source_doc TEXT);
CREATE TABLE relations (
  source_id TEXT, target_id TEXT, predicate TEXT, source_doc TEXT,
  guard_json TEXT, valid_from TEXT, valid_to TEXT, weight REAL DEFAULT 1.0,
  status TEXT DEFAULT 'proposed', evidence TEXT);
CREATE TABLE aliases (entity_id TEXT, alias TEXT, kind TEXT);
CREATE TABLE milestones (
  id TEXT PRIMARY KEY, name TEXT, anchor TEXT, offset_days INTEGER, window_days INTEGER,
  owner_role TEXT, blocking INTEGER, source_doc TEXT, norm_rank INTEGER);
CREATE TABLE milestone_deps (milestone_id TEXT, depends_on TEXT);
CREATE TABLE norms (rank INTEGER PRIMARY KEY, kind TEXT, label TEXT);
INSERT INTO norms VALUES
  (1,'ley','Ley / norma con rango de ley'), (2,'real_decreto','Real Decreto'),
  (3,'orden_ministerial','Orden ministerial'), (4,'estatuto','Estatuto del organismo'),
  (5,'reglamento_interno','Reglamento interno'), (6,'instruccion','Instrucción de Gerencia'),
  (7,'nota_interna','Nota o guía interna');
CREATE INDEX idx_alias_kind ON aliases(kind);
CREATE INDEX idx_ms_anchor ON milestones(anchor, offset_days);
"""


def fold(text):
    text = unicodedata.normalize("NFKD", text.lower())
    text = "".join(c for c in text if not unicodedata.combining(c))
    return " ".join(re.sub(r"[^\w\s]", " ", text).split())


def eid(type_, name):
    return str(uuid.uuid5(uuid.NAMESPACE_OID, f"{type_}:{fold(name)}"))


ENTITIES = [  # (type, name, description, source_doc)
    ("ROLE", "Director de centro", "", "estatuto-csic.md"),
    ("ROLE", "Gerente del centro", "", "organigrama.md"),
    ("UNIT", "Vicepresidencia de Organización", "", "estatuto-csic.md"),
    ("UNIT", "Secretaría General", "", "estatuto-csic.md"),
    ("PERSON", "Elena Ruiz", "", "organigrama.md"),
    ("PERSON", "Carmen Soto", "", "organigrama.md"),
    ("POLICY", "Delegación de firma", "umbral 15.000 EUR", "reglamento-firma.md"),
    ("PROCESS", "Declaración de bienes y actividades", "", "rd-declaraciones.md"),
    ("PROCESS", "Plan de actuación del centro", "", "guia-planes.md"),
    ("PROCESS", "Propuesta de presupuesto del centro", "", "instruccion-presupuesto.md"),
]
RELATIONS = [  # (subject, predicate, object, source_doc, guard_json, valid_from, valid_to, weight)
    ("Director de centro", "rinde_cuentas_a", "Vicepresidencia de Organización", "estatuto-csic.md", None, None, None, 1.0),
    ("Vicepresidencia de Organización", "ocupado_por", "Carmen Soto", "organigrama.md", None, None, None, 1.0),
    ("Plan de actuación del centro", "se_presenta_ante", "Vicepresidencia de Organización", "guia-planes.md", None, None, None, 1.0),
    ("Director de centro", "nombrado_por", "Vicepresidencia de Organización", "estatuto-csic.md", None, None, None, 1.0),
    ("Delegación de firma", "requiere_aprobacion_de", "Gerente del centro", "reglamento-firma.md",
     '{"amount_gt":15000,"currency":"EUR"}', None, None, 1.0),
    ("Delegación de firma", "ejercida_por", "Director de centro", "reglamento-firma.md",
     '{"amount_lte":15000,"currency":"EUR"}', None, None, 1.0),
    ("Gerente del centro", "ocupado_por", "Elena Ruiz", "organigrama.md", None, None, None, 1.0),
    # The hub probe: a second policy that shares Gerente del centro (Rule 15b).
    ("Propuesta de presupuesto del centro", "se_presenta_ante", "Gerente del centro", "instruccion-presupuesto.md", None, None, None, 1.0),
    ("Declaración de bienes y actividades", "se_presenta_ante", "Secretaría General", "rd-declaraciones.md", None, None, None, 1.0),
    ("Declaración de bienes y actividades", "mencionada_en", "Plan de actuación del centro", "guia-bienvenida.md", None, None, None, 0.3),
]
ALIASES = [
    ("Vicepresidencia de Organización", "a quién rindo cuentas", "question"),
    ("Vicepresidencia de Organización", "VORI", "acronym"),
    ("Delegación de firma", "puedo firmar", "question"),
    ("Delegación de firma", "hasta cuánto puedo firmar", "question"),
    ("Declaración de bienes y actividades", "qué papeles tengo que presentar", "question"),
    ("Declaración de bienes y actividades", "declaración de bienes", "name"),
    ("Gerente del centro", "gerente", "colloquial"),
    ("Director de centro", "director", "colloquial"),
]
MILESTONES = [  # (id, name, anchor, offset_days, window_days, owner_role, blocking, source_doc, norm_rank)
    ("m_posesion", "Toma de posesión", "appointment", 20, 0, "Secretaría General", 1, "estatuto-csic.md", 4),
    ("m_delegacion", "Solicitud de delegación de firma", "possession", 15, 5, "Gerente del centro", 0, "reglamento-firma.md", 5),
    ("m_junta", "Constitución de la Junta de Instituto", "possession", 45, 15, "Secretaría General", 1, "reglamento-junta.md", 5),
    ("m_bienes_rd", "Declaración de bienes y actividades", "appointment", 90, 0, "Secretaría General", 0, "rd-declaraciones.md", 2),
    ("m_bienes_guia", "Declaración de bienes y actividades", "appointment", 30, 0, "Secretaría General", 0, "guia-bienvenida.md", 7),
    ("m_plan", "Plan de actuación del centro", "possession", 120, 30, "Vicepresidencia de Organización", 0, "guia-planes.md", 7),
    ("m_presupuesto", "Propuesta de presupuesto del centro", "fiscal_year_start", -45, 10, "Gerente del centro", 0, "instruccion-presupuesto.md", 6),
]
DEPS = [("m_delegacion", "m_posesion"), ("m_junta", "m_posesion"),
        ("m_bienes_rd", "m_posesion"), ("m_plan", "m_junta")]


def build():
    DB.unlink(missing_ok=True)
    db = sqlite3.connect(DB)
    db.executescript(SCHEMA)
    type_of = {n: t for t, n, _, _ in ENTITIES}
    for t, n, d, doc in ENTITIES:
        db.execute("INSERT INTO entities VALUES (?,?,?,?,?)", (eid(t, n), n, t, d, doc))
    for s, p, o, doc, g, vf, vt, w in RELATIONS:
        db.execute("INSERT INTO relations VALUES (?,?,?,?,?,?,?,?,'approved',NULL)",
                   (eid(type_of[s], s), eid(type_of[o], o), p, doc, g, vf, vt, w))
    for n, a, k in ALIASES:
        db.execute("INSERT INTO aliases VALUES (?,?,?)", (eid(type_of[n], n), a, k))
    db.executemany("INSERT INTO milestones VALUES (?,?,?,?,?,?,?,?,?)", MILESTONES)
    db.executemany("INSERT INTO milestone_deps VALUES (?,?)", DEPS)
    db.commit()
    counts = {t: db.execute(f"SELECT COUNT(*) FROM {t}").fetchone()[0]  # noqa: S608
              for t in ("entities", "relations", "aliases", "milestones", "milestone_deps")}
    print("built", DB.name, counts)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    build()
```

Anchored-milestone resolution, with normative precedence and dependency checking:

```python
"""Resolve anchored milestones against one director's own dates.

The onboarding-specific engine. A deadline in this corpus is stored as an offset
from an event in the director's appointment, so the same graph produces a
different calendar per person, computed deterministically at query time.

Also resolves contradictions by normative rank instead of dropping one side.
"""
import sqlite3
import sys
from datetime import date, timedelta
from pathlib import Path

DB = Path(__file__).resolve().parent / "onboarding.db"


def resolve_anchors(appointment, possession=None, fiscal_year_start=None):
    """Anchors come from the session, never from the graph."""
    appointment = date.fromisoformat(appointment) if isinstance(appointment, str) else appointment
    anchors = {"appointment": appointment}
    if possession:
        anchors["possession"] = (date.fromisoformat(possession)
                                 if isinstance(possession, str) else possession)
    if fiscal_year_start:
        anchors["fiscal_year_start"] = (date.fromisoformat(fiscal_year_start)
                                        if isinstance(fiscal_year_start, str)
                                        else fiscal_year_start)
    return anchors


def resolve_milestones(db, anchors, today=None):
    """Return milestones with absolute dates, precedence applied, deps checked."""
    today = today or date.today()
    rows = db.execute("""
        SELECT m.id, m.name, m.anchor, m.offset_days, m.window_days,
               m.owner_role, m.blocking, m.source_doc, m.norm_rank, n.label
        FROM milestones m LEFT JOIN norms n ON n.rank = m.norm_rank
        ORDER BY m.norm_rank
    """).fetchall()

    # Precedence: same milestone name asserted by two sources -> lower rank wins,
    # and the loser is retained so the answer can disclose the conflict.
    best, conflicts = {}, []
    for r in rows:
        key = r[1]
        if key not in best:
            best[key] = r
        else:
            conflicts.append((best[key], r))

    out = []
    for name, r in best.items():
        (mid, _n, anchor, offset, window, owner, blocking, doc, rank, label) = r
        base = anchors.get(anchor)
        if base is None:
            out.append({"id": mid, "name": name, "date": None, "anchor": anchor,
                        "offset": offset, "window": window, "owner": owner,
                        "blocking": bool(blocking), "src": doc, "norm": label,
                        "status": "anchor_unknown"})
            continue
        due = base + timedelta(days=offset)
        if today > due + timedelta(days=window):
            status = "overdue"
        elif today >= due - timedelta(days=max(window, 14)):
            status = "due_now"
        else:
            status = "upcoming"
        out.append({"id": mid, "name": name, "date": due, "anchor": anchor,
                    "offset": offset, "window": window, "owner": owner,
                    "blocking": bool(blocking), "src": doc, "norm": label,
                    "status": status})

    by_id = {m["id"]: m for m in out}
    for mid, dep in db.execute("SELECT milestone_id, depends_on FROM milestone_deps"):
        if mid in by_id and dep in by_id:
            by_id[mid]["blocked_by"] = by_id[dep]["name"] if by_id[dep]["blocking"] else None

    out.sort(key=lambda m: (m["date"] is None, m["date"] or date.max))
    return out, conflicts


def as_text(milestones, conflicts, anchors, today=None):
    today = today or date.today()
    lines = [f"Calendario derivado del nombramiento ({anchors['appointment'].isoformat()})"
             f" · hoy {today.isoformat()}", ""]
    for m in milestones:
        if m["status"] == "anchor_unknown":
            lines.append(f"  [?]        {m['name']}: {m['offset']:+d} días respecto a "
                         f"«{m['anchor']}», fecha aún no determinable "
                         f"— preguntar al usuario ({m['src']})")
            continue
        mark = {"overdue": "[VENCIDO]", "due_now": "[AHORA]  ", "upcoming": "[  ]     "}[m["status"]]
        tol = f" ±{m['window']}d" if m["window"] else " (plazo fijo)"
        blocked = f" · requiere antes: {m['blocked_by']}" if m.get("blocked_by") else ""
        lines.append(f"  {mark} {m['date'].isoformat()}{tol}  {m['name']}"
                     f" — ante {m['owner']}{blocked} ({m['src']})")
    if conflicts:
        lines.append("")
        for winner, loser in conflicts:
            lines.append(
                f"  CONFLICTO en «{winner[1]}»: prevalece {winner[3]:+d} días "
                f"según {winner[9]} ({winner[7]}); una fuente de rango inferior "
                f"indica {loser[3]:+d} días ({loser[7]}). Verificar antes de actuar.")
    return "\n".join(lines)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    db = sqlite3.connect(DB)
    anchors = resolve_anchors("2026-06-01", possession="2026-06-21",
                              fiscal_year_start="2027-01-01")
    ms, conflicts = resolve_milestones(db, anchors, today=date(2026, 8, 19))
    print(as_text(ms, conflicts, anchors, today=date(2026, 8, 19)))

    print("\n--- misma base de conocimiento, otro director (nombrado ayer):")
    a2 = resolve_anchors("2026-08-18")
    ms2, _ = resolve_milestones(db, a2, today=date(2026, 8, 19))
    print(as_text(ms2, [], a2, today=date(2026, 8, 19)))
```

Seeding with question phrases, accent folding, locale-aware parameter extraction, guarded walk, and the near-miss path:

```python
"""Seeding for users who do not know the internal vocabulary.

A new director asks "a quién rindo cuentas" and names no entity. Lexical seeding
on entity names finds nothing and the miss is silent. Three mechanisms here:

  1. question-phrase aliases, matched before names
  2. accent- and case-folded matching, because nobody types accents reliably
  3. near-miss candidates on a total miss, so the answer offers a way forward
     instead of a dead end
"""
import re
import sqlite3
import sys
import time
import unicodedata
from pathlib import Path

DB = Path(__file__).resolve().parent / "onboarding.db"

STOP = {"a", "al", "ante", "como", "con", "cual", "cuando", "cuanto", "de", "del",
        "donde", "el", "en", "es", "esta", "hasta", "la", "las", "lo", "los", "me",
        "mi", "para", "por", "que", "quien", "se", "si", "sobre", "su", "tengo",
        "un", "una", "y", "yo", "puedo", "debo", "hay"}


def fold(text):
    """Lowercase, strip accents and punctuation. Spanish users type 'quien'."""
    text = unicodedata.normalize("NFKD", text.lower())
    text = "".join(c for c in text if not unicodedata.combining(c))
    return " ".join(re.sub(r"[^\w\s]", " ", text).split())


def _variants(token):
    """Expand a token into the forms it might match, and do this to BOTH sides.

    Spanish pluralises consonant-final words with '-es' (declaracion ->
    declaraciones) and vowel-final ones with '-s'; English mostly '-s'. Trimming
    a single 's' turns 'declaraciones' into 'declaracione' and still misses.
    Expanding both sides into a variant set is symmetric and handles both, which
    matters more than being linguistically right.
    """
    out = {token}
    if len(token) > 3 and token.endswith("s"):
        out.add(token[:-1])
    if len(token) > 4 and token.endswith("es"):
        out.add(token[:-2])
    return out


def seed(db, question):
    """Two passes. Exact phrase first; token-overlap fallback second.

    The fallback exists because users conjugate and pluralise: an alias reading
    'dar de alta un proveedor' does not contain 'doy de alta un proveedor', and
    'declaración de bienes' does not contain 'declaraciones de bienes'. Exact
    matching alone misses both, silently.
    """
    q = " " + fold(question) + " "
    rows = db.execute("""
        SELECT a.entity_id, a.alias, a.kind, e.name FROM aliases a
        JOIN entities e ON e.id = a.entity_id
        UNION ALL
        SELECT id, name, 'name', name FROM entities
    """).fetchall()
    order = {"question": 0, "acronym": 1, "name": 2, "colloquial": 3}
    rows.sort(key=lambda r: (order.get(r[2], 9), -len(r[1])))

    hits, trace = [], []
    for eid, alias, kind, ename in rows:
        if f" {fold(alias)} " in q and eid not in hits:
            hits.append(eid)
            trace.append((kind, alias, ename))
    if hits:
        return hits, trace
    q_variants = {v for t in q.split() for v in _variants(t)}
    for eid, alias, kind, ename in rows:               # pass 2: token overlap
        tokens = [t for t in fold(alias).split() if t not in STOP and len(t) > 3]
        hitn = sum(1 for t in tokens if _variants(t) & q_variants)
        if tokens and hitn / len(tokens) >= 0.6 and eid not in hits:
            hits.append(eid)
            trace.append((kind, alias + " [aprox.]", ename))
    return hits, trace


def near_misses(db, question, limit=3):
    """On a total miss, offer candidates by token overlap. Never guess an answer."""
    tokens = {t for t in fold(question).split() if t not in STOP and len(t) > 3}
    if not tokens:
        return []
    scored = {}
    for eid, label, ename in db.execute("""
        SELECT a.entity_id, a.alias, e.name FROM aliases a
        JOIN entities e ON e.id = a.entity_id
        UNION ALL SELECT id, name, name FROM entities"""):
        overlap = tokens & set(fold(label).split())
        if overlap:
            score = len(overlap) / max(len(tokens), 1)
            if score > scored.get(ename, (0,))[0]:
                scored[ename] = (score, label)
    return sorted(((n, s, l) for n, (s, l) in scored.items()),
                  key=lambda x: -x[1])[:limit]


def extract_amount(question):
    """Parse on the RAW string: fold() strips '.' and would turn 40.000 into 40 000.

    es-ES convention: '.' groups thousands, ',' is the decimal mark. Getting this
    backwards silently changes which approval branch is returned, so separators
    are handled explicitly instead of letting float() guess.
    """
    text = question.lower()
    m = (re.search(r"(\d[\d.\s]*(?:,\d+)?)\s*(?:eur\b|euros?\b|€)", text)
         or re.search(r"€\s*(\d[\d.\s]*(?:,\d+)?)", text))
    if not m:
        return None
    raw = re.sub(r"\s", "", m.group(1)).rstrip(".")
    if "," in raw:                                   # 40.000,50 -> 40000.50
        raw = raw.replace(".", "").replace(",", ".")
    elif re.fullmatch(r"\d{1,3}(\.\d{3})+", raw):    # 40.000 -> 40000
        raw = raw.replace(".", "")
    try:
        value = float(raw)
    except ValueError:
        return None
    return value if value > 0 else None


def guard_ok(guard_json, amount, scope=None):
    """(keep, resolved). Numeric guards are permissive when the parameter is
    missing (kept, flagged); scope guards are RESTRICTIVE; an unknown key is
    unresolved, never a silent pass (Rule 28b)."""
    if not guard_json:
        return True, True
    import json
    resolved = True
    for key, expected in json.loads(guard_json).items():
        if key in ("amount_gt", "amount_lte"):
            if amount is None:
                resolved = False
            elif key == "amount_gt" and not amount > expected:
                return False, True
            elif key == "amount_lte" and not amount <= expected:
                return False, True
        elif key == "currency":
            # This corpus's extractor only parses euro amounts (Rule 26), so a
            # detected amount is EUR; a guard in another currency cannot match.
            if amount is not None and expected != "EUR":
                return False, True
            if amount is None:
                resolved = False
        elif key == "scope":
            if scope != expected:
                return False, True
        else:
            resolved = False
    return True, resolved


def in_window(vf, vt, as_of):
    """as_of=None means history: every window passes (Rule 15c)."""
    if not as_of or (not vf and not vt):
        return True
    return (not vf or as_of >= vf) and (not vt or as_of <= vt)


GENERIC_WEIGHT = 0.5   # at or below this, an edge is terminal: it is returned
                       # but does not expand the frontier (default to sweep)


def recall(question, hops=2, as_of="today", scope=None):
    """as_of defaults to today; None returns every expired delegation as current."""
    t0 = time.perf_counter()
    if as_of == "today":
        as_of = time.strftime("%Y-%m-%d")
    db = sqlite3.connect(DB)
    seeds, trace = seed(db, question)
    amount = extract_amount(question)

    if not seeds:
        return {"seeds": [], "trace": [], "facts": [],
                "candidates": near_misses(db, question),
                "ms": (time.perf_counter() - t0) * 1000, "amount": amount}

    # Directional discipline (Rule 15b): forward expands; reverse is a seed-level
    # privilege; a node reached backwards beyond the seed neither expands nor
    # contributes a fact. Gerente del centro and Secretaría General are hubs here.
    frontier, reached, facts = list(seeds), set(seeds), []
    for hop in range(hops):
        nxt = []
        marks = ",".join("?" * len(frontier))
        rows = db.execute(f"""
            SELECT e1.name, r.predicate, e2.name, r.source_doc, r.guard_json,
                   r.target_id, r.source_id, r.weight, r.valid_from, r.valid_to
            FROM relations r
            JOIN entities e1 ON e1.id = r.source_id
            JOIN entities e2 ON e2.id = r.target_id
            WHERE r.status = 'approved'
              AND (r.source_id IN ({marks}) OR r.target_id IN ({marks}))
            ORDER BY r.weight DESC, r.rowid""", (*frontier, *frontier)).fetchall()  # noqa: S608
        for s, p, t, doc, guard, tid, sid, w, vf, vt in rows:
            keep, resolved = guard_ok(guard, amount, scope)
            if not keep or not in_window(vf, vt, as_of):
                continue
            forward = sid in frontier
            reverse = (not forward) and tid in frontier
            if reverse and hop > 0:
                continue          # reverse beyond the seed: recorded nowhere, returned nowhere
            key = (s, p, t)
            if key in {(f[0], f[1], f[2]) for f in facts}:
                continue
            facts.append((s, p, t, doc, resolved))
            if w <= GENERIC_WEIGHT:
                continue          # terminal: contributes a fact, does not expand or claim
            nid = tid if forward else sid
            if nid not in reached:
                reached.add(nid)
                nxt.append(nid)
        frontier = nxt
        if not frontier:
            break
    return {"seeds": seeds, "trace": trace, "facts": facts, "candidates": [],
            "ms": (time.perf_counter() - t0) * 1000, "amount": amount}


def as_text(r):
    if not r["facts"]:
        out = ["memoria: 0 hechos (la base de conocimiento no cubre esta pregunta)"]
        if r["candidates"]:
            out.append("  quizá se refiere a: "
                       + "; ".join(f"{n} («{l}»)" for n, _s, l in r["candidates"]))
        out.append("  No hay respuesta en la base documental. No inferir.")
        return "\n".join(out)
    head = f"memoria: {len(r['facts'])} hechos en {r['ms']:.0f} ms"
    if r["amount"]:
        head += f" · importe detectado: {r['amount']:,.0f} EUR"
    if r["trace"]:
        kind, alias, ename = r["trace"][0]
        head += f" · entrada por {kind}: «{alias}» → {ename}"
    lines = [f"  {s} --[{p}]--> {t}"
             f"{'' if resolved else ' [condición sin resolver: falta el importe]'}"
             f"   ({doc})" for s, p, t, doc, resolved in r["facts"]]
    return head + "\n\n" + "\n".join(lines)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    questions = [
        "¿A quién rindo cuentas?",
        "a quien rindo cuentas",                      # sin acentos ni signos
        "¿Puedo firmar un contrato de 40.000 euros?",
        "¿Puedo firmar un contrato de 8.000 euros?",
        "hasta cuánto puedo firmar",
        "¿Qué papeles tengo que presentar?",
        "¿Cómo solicito acceso al wifi del centro?",
    ]
    for q in questions:
        print(f"\n########## {q}")
        print(as_text(recall(q)))
```

---

## 14. Glossary

**Question-phrase alias** — a colloquial phrasing stored as a seeding surface, matched before entity names.
**Folding** — accent and punctuation stripping, applied to text matching only, never to numeric extraction.
**Anchor** — a personal event (appointment, possession, fiscal-year start) from which deadlines are computed; supplied by the session.
**Anchored deadline** — `anchor + offset_days`, resolved per user at query time.
**Window** — administrative tolerance around a deadline; zero means statutory.
**Blocking milestone** — one that must complete before its dependents can proceed.
**Normative rank** — a source document's position in the legal hierarchy; the precedence key.
**Guard** — structured applicability conditions on a relation, evaluated by the retriever rather than the model.
**Near-miss candidate** — an entity offered on a total seeding miss, by token overlap, without answering.
**Fail closed** — returning nothing rather than something plausible, on authority questions.

---

*Every code block above was executed against the synthetic corpus that Part 13 now ships (before v1.2 the data was not included and the outputs could not be reproduced). The locale bug in Part 6 was found by running the code and is documented rather than quietly fixed; so was the hub leak Rule 15b now names, reproduced on this corpus before the walk had directional discipline. Assume your corpus contains equivalents and write the unit tests that would catch them. Derived from the MIT-licensed `graph-memory-starter` (Glitch Cat Club, read at commit 496a6e9, 2026-09-08): the three-table store, name-derived entity ids, the seed-then-walk shape, hook delivery, and — in [v1.1] — the no-quote-no-entry evidence gate and the deferred write path. Guards on edges, directional discipline, terminal predicates, two-pass folded seeding, the review gate and every output contract are this family's own; `00-knowledge-graphs-general-manual.md` Appendix D lists the divergences. Where this manual and the general manual disagree, §0.4 of the general manual says which wins.*
