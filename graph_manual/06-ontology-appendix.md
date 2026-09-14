# Appendix: The Ontology

**A specialised appendix to `00-knowledge-graphs-general-manual.md`.** It expands Part 3 of the general manual (deriving the vocabulary), §3.4 (grounding), §5.3 (the identity register) and Part 12 (the write path) into one place, for the person or agent who must produce, review or repair an ontology for a document graph. Where this appendix and the general manual disagree, the general manual wins (its §0.4). Sections marked **Rule** are constraints; rules here are numbered within this appendix.

Version 1.0 · 2026-09-08 · Draws on the general manual v1.2, the interview of `04`, the lessons of `05`, and the external sources verified in the general manual's Appendix F. The code block was executed.

---

## Table of contents

1. [What the ontology is, and why the graph is only as good as it](#1-what-the-ontology-is-and-why-the-graph-is-only-as-good-as-it)
2. [The parts of an ontology for retrieval](#2-the-parts-of-an-ontology-for-retrieval)
3. [How to define it: the procedure](#3-how-to-define-it-the-procedure)
4. [Human-made or model-made](#4-human-made-or-model-made)
5. [What the model needs to draft a good proposal](#5-what-the-model-needs-to-draft-a-good-proposal)
6. [How a well-organised document base helps](#6-how-a-well-organised-document-base-helps)
7. [Grounding, reification and the two layers](#7-grounding-reification-and-the-two-layers)
8. [Testing an ontology before populating it](#8-testing-an-ontology-before-populating-it)
9. [Living with it: change, drift and ownership](#9-living-with-it-change-drift-and-ownership)
10. [Anti-patterns](#10-anti-patterns)
11. [Reference: a vocabulary linter](#11-reference-a-vocabulary-linter)
12. [Glossary](#12-glossary)

---

## 1. What the ontology is, and why the graph is only as good as it

In this family of manuals the word *ontology* means something small and concrete: **the closed list of things the graph may contain, the closed list of relations that may connect them, a written definition and a fixed direction for each, and the words users use for them.** It is not a philosophy of the domain and it is not a large public schema imported wholesale. It is the contract between the documents, the extraction, the store and the questions.

Everything downstream inherits it:

- **Extraction** reads every document against it. A type the ontology lacks is a fact that has no home and is silently dropped or misfiled. A predicate defined loosely is applied one way on page one and another way on page nine hundred (`00` §3.4).
- **Seeding** matches questions to entities through the aliases the ontology records. A vocabulary built from documents alone seeds on jargon nobody types; one built from questions seeds on how people actually ask (`00` Rules 27–28).
- **Walking** follows predicates. A vocabulary with one generic "related to" predicate carrying half the edges walks into every neighbourhood; one with typed, weighted predicates walks the chain and stops (`00` Rules 33–34).
- **Precedence** needs authority and satellite relations to exist as first-class predicates; without them a friendly guide outranks the policy it summarises (`00` Rule 40; `05` lessons 4–5).
- **Evaluation** asserts on identifiers the ontology minted. An ontology that changes shape under the evals makes every measurement incomparable.

The general manual's Rule 1 says no vocabulary in any manual is a starting set. The reason is the same in every direction: a borrowed list models someone else's questions, and because it looks plausible nobody notices until the corpus has been extracted against it and the answers are wrong in ways that are hard to name.

**Rule 1.** The ontology is derived from *this* corpus and *these* users' questions, and it is closed: a fixed list of types, a fixed list of predicates, each with a written definition, a source for that definition and a direction. Anything extraction meets that is not on the list goes to the reject log, never into the store.

**Rule 2.** Small beats complete. Ten to twenty predicates for most projects; a domain layer adds five to ten more. A radar keeps to five to twelve because aggregation punishes width (`01` Rule 4). Stop when about 90% of the real questions are expressible and log the rest as known gaps (`00` §3.1). The last 10% is where question shapes stop recurring, and modelling them is the open-vocabulary failure this appendix exists to prevent.

---

## 2. The parts of an ontology for retrieval

| Part | What it holds | Where it lives | Who owns it |
|---|---|---|---|
| **Entity types** | The kinds of things: a policy, a role, a person, a unit, a process, a milestone, an instrument | `vocabulary.md`; `entities.type` | The domain, confirmed by the owner |
| **Predicates** | The named, directed relations between types, each with a one-line definition and a weight | `vocabulary.md`; `relations.predicate` | The domain, confirmed by the owner |
| **Definitions and grounding** | One sentence per type and predicate, plus its source: a public standard, a governing document, or "home-grown, because…" | `vocabulary.md`; travels in every extraction prompt | The owner writes or approves |
| **Aliases** | How users say each thing: names, acronyms, colloquial forms, whole question phrases | `aliases` table with `kind` and `origin` | Users, via their questions; curated by the owner |
| **Guards and time** | Which predicates carry a threshold, a scope, a validity window | flags in `vocabulary.md`; columns on `relations` | The domain |
| **Authority tiers** | The closed rank of document kinds: core, supporting, peripheral | `sources.tier` | The organisation; nobody else can supply it |
| **Identity register** | One golden record per real-world thing and all its spellings | `entities` + `aliases` + `merged_into` | People review; detectors propose |
| **The competency questions** | The 15–30 real questions the graph must answer, verbatim, a third held out | `questions/` | Users; never the builder |

The last row is the part most often forgotten and the one everything else is tested against. An ontology without its questions is an opinion.

---

## 3. How to define it: the procedure

The procedure is the general manual's §3.1, given a name and a source in v1.1: the **competency questions** method (Grüninger and Fox, 1995; popularised by *Ontology Development 101*, Noy and McGuinness, 2001). In product form it is the six-question interview of `04` Part 2. The steps, with what each produces:

1. **Collect 15–30 real questions**, in the users' original wording, including the sloppy ones. Answer five by hand and write down every document you opened — *especially the ones the question gave no reason to open*. Those are the relations the graph exists for. **Output:** `questions/tune.yaml`, `questions/held_out.yaml` (about a third, never tuned against).
2. **Name the things.** Recurring nouns across the questions and the sample documents become entity types. Merge synonyms; keep the fullest form as the name and the rest as aliases. **Output:** the type list with a draft definition each.
3. **Name the connections.** Recurring verbs and prepositions between confirmed things become predicates, each with a direction and a one-line definition. Test each candidate with the question it would answer; a predicate for which no plausible question exists does not earn its place (`02` Rule 11). **Output:** the predicate list.
4. **Ground every definition** (Part 7 below). **Output:** a source per entry.
5. **Rank the documents.** Ask the person who knows the corpus to place each document kind in one of three tiers. **Output:** `authority.yaml`, provisional until confirmed.
6. **Mark time and conditions.** For each predicate: does it ever stop being true? does it depend on an amount or a scope? **Output:** guard and window flags that the extraction prompt is told to fill.
7. **Split core from domain** where the corpus spans areas (Part 7). **Output:** the layer assignment.
8. **Write it down as a proposal** — `vocabulary.md` with types, predicates, definitions, sources, directions, aliases, tiers, flags, uncertainties and the evidence sentences behind each candidate — and **stop**. Nothing is extracted until the owner has confirmed it (`00` Rule 8).

**Rule 3.** The questions come first and the builder never writes them. Plausible questions authored by whoever builds the graph look real, seed the alias table, and hide the vocabulary gap the graph was meant to close (`00` §0.5 gate; `04` Rule 6). If no questions exist, run the corpus bootstrap (§3.2 of the general manual) and stop at the proposal.

**Rule 4.** Every predicate is directed and its direction is written next to its definition. A mixed-direction predicate makes traversal results depend on data-entry order (`00` Rule 10). The reading convention throughout this family is *subject → predicate → object*, "a policy *requires approval of* a role", never the reverse.

**Rule 5.** A definition is one sentence a reviewer could disagree with. "A person" is not a definition; "a named human being who appears in a document as holder, signatory or substitute" is. Two predicates whose definitions cannot be told apart are one predicate — the *define* step of extract–define–canonicalise (Zhang and Soh, EMNLP 2024) exists to make that visible.

---

## 4. Human-made or model-made

Both routes end in the same artefact, `vocabulary.md`, and both end with a person confirming it. They differ in who drafts, what evidence the draft carries, and what each is bad at.

| | **Human-drafted** (interview, workshop) | **Model-drafted** (corpus bootstrap) |
|---|---|---|
| Starts from | The users' questions and the owner's knowledge of what rules over what | A stratified sample of the corpus, 15–25 documents across every kind |
| Good at | Authority ranking; naming what matters; knowing which document is dead; the questions themselves | Coverage of what the documents actually say; spotting recurring relations across many pages; document-to-document relations (amends, annexes, supersedes) that people forget to name |
| Bad at | Completeness across a large corpus; remembering rare document kinds; consistency of definitions over time | Authority (it cannot know which of two contradicting documents rules); ownership; distinguishing a synonym from a distinct concept; anything not in the sample |
| Evidence it carries | The owner's word — record who and when | Frequency, two verbatim sentences and document ids per candidate; its own uncertainty flags |
| Typical failure | Ten types, forty predicates, half of them never asked about | A predicate per verb in the corpus; a type per noun; `DOCUMENT` as an entity type; conditions in descriptions |
| Time to a proposal | Hours to days | Minutes |
| What it cannot replace | — | The owner's confirmation, the authority ranking, the competency questions |

**Rule 6.** A model may *draft* the ontology; it may not *commit* it. The bootstrap output is a proposal with evidence (`00` Rule 8), shown with a distinct marker until each item is confirmed (`04` Rule 8). The same applies to a model's later suggestions: a predicate the reject log shows fifty times becomes a *vocabulary card* the owner answers, not a silent addition.

**Rule 7.** The model never supplies authority, ownership or truth. It can say "these two documents state different thresholds"; it cannot say which one rules. It can say "these two names may be one entity"; it cannot merge them (`00` Rule 18). It can propose that a relation exists; it cannot approve it (`00` Rule 55). "An LLM can do the extraction; it cannot own what is true" — the sentence from the source material that the general manual's §1.1 quotes is the whole of this rule.

The best working arrangement in this family's experience is **model drafts, human decides, model extracts against what the human decided, human confirms clusters**. The cost of that ordering is one review cycle; the cost of skipping it is re-extracting the corpus (`00` Rule 8).

---

## 5. What the model needs to draft a good proposal

A model asked to "propose an ontology for these documents" with nothing else returns a plausible generic schema: organisation, person, location, date, a predicate per verb. The GraphRAG team's own default extraction prompt did exactly that and they added a corpus-reading step to fix it (Microsoft Research, 2024 — `00` Appendix F). To draft something specific to this corpus, the model needs the following, in this order of importance:

1. **The competency questions, verbatim.** Without them the model optimises for the documents; with them it optimises for the answers. Ten questions change the proposal more than a hundred documents do.
2. **A stratified sample, not a big one.** Fifteen to twenty-five documents chosen by *kind* — every kind present, the rare ones included — because rare kinds (the delegation memo, the side letter, the annex) carry the relations that justify a graph (`00` §3.2). Volume sampling returns the invoices.
3. **The instruction to extract only what is stated and to quote it.** Two verbatim sentences per candidate type and predicate, with document ids. A candidate without evidence is a guess and is dropped before the owner sees it (`00` Part 12; `04` Rule 8).
4. **The instruction to look for document-to-document relations explicitly**: which amends which, which annex belongs to which body, which version supersedes which. Entity-focused extraction misses these, and in document-heavy corpora they carry most of the routing value (`00` §3.2 step 4).
5. **Naming conventions.** Fullest form as the canonical name, short forms as aliases; the language and register of the corpus; whether roles and their holders are distinct (they always are, `00` Part 17).
6. **The core layer, if one exists**, with its definitions — so the model extends it instead of re-inventing approval or supersession under new names (`00` §3.3, Rule 9).
7. **What not to do**: no `DOCUMENT` as an entity type (documents are sources, `01` Rule 5); no conditions in descriptions (they go on edges as guards, `00` Part 9); no open-ended predicate list; no merging of near-duplicate names (flag them instead).
8. **The instruction to flag its own uncertainty**: every predicate it could not evidence twice, every pair of terms that might be one concept, every type it inferred rather than read.
9. **Folder, tag and front-matter structure, if the corpus has them** — as hints for authority tiers and aliases, never as types (Part 6).
10. **Nothing about the answer shape.** Scores, rankings, importance, editorial groupings belong to consumers, not to the ontology (`01` Rule 3).

An abstract bootstrap prompt that carries all of this is the extraction prompt of `00` Part 12 turned around: instead of "extract against this closed vocabulary", it says "propose the closed vocabulary that would let these questions be answered from these documents, with two quoted sentences per item, and stop". The output format is the same `vocabulary.md`.

**Rule 8.** Give the model the questions before the documents, the sample before the corpus, and the demand for quotes before anything else. A proposal drafted without those three is not worth the owner's review time.

---

## 6. How a well-organised document base helps

A corpus with meaningful folders, consistent file names, tags or front matter is a real advantage. It is also a trap if its structure is mistaken for the ontology. What each kind of structure can and cannot give:

| Structure in the corpus | What it reliably gives | What it must not become |
|---|---|---|
| **Folders by document family** (Contracts, HR, Procurement, Minutes) | The domain layers (`00` §3.3); the sampling strata for the bootstrap; a first guess at authority tier per folder; the owner per family | One vocabulary per folder — the questions that justify a graph cross folders, and with independent vocabularies those edges silently do not resolve |
| **File-name conventions** (`Anexo II — Contrato marco 2024`, `v3`, `sustituido`) | Deterministic stage-2 classification: kind, tier, principal link, supersession, with no model (`04` Rule 1; `05` lessons 5, 16) | The only identity — a renamed or duplicated file breaks it; content hash and title pattern together |
| **Tags** | Alias candidates (people tag in their own words); `covers` hints (a tag names what a document is about); coverage statistics for the owner | Entity types or predicates — tags are open, inconsistent and untyped by nature; the 150-value free-text `doc_type` of `05` lesson 9 is what a tag vocabulary becomes when promoted to a key |
| **Front matter** (type, entities, links) | Mechanical extraction that may be auto-approved (`00` Rule 55): the document's declared type, what it is authoritative for, what it links to | A substitute for the definitions — front matter with no governing definition drifts note by note, the failure of unmanaged "second brains" (`00` §3.4) |
| **A document register or index** (ids, versions, owners) | Stable identifiers for provenance (`00` Rule 11); the supersession chain; the owner per family | — this is the best thing a corpus can have; if it exists, build on it |
| **Existing glossaries, term dictionaries, org charts** | Grounded definitions and the identity register's seed: canonical names and known aliases | A type list to import wholesale (Rule 1) |

The general principle: **structure in the corpus is evidence for the ontology, never the ontology.** Folders tell you where the domains are; names tell you what kind a document is; tags tell you how people talk; front matter tells you what a document claims to be about. The ontology is still derived from the questions and confirmed by the owner, and the structure is then used mechanically, at stage 1–2, where it costs nothing and needs no review.

**Rule 9.** Use corpus structure for what it is: deterministic classification (kind, tier, principal, supersession), sampling strata, alias candidates and covers hints. Never promote a folder name to a type, a tag to a predicate, or front matter to a definition.

**Rule 10.** Where a corpus has none of this, do not create it by hand before building. Stage 1–2 patterns over titles and content, plus a content hash, recover most of it; what they cannot recover — authority, ownership — comes from the interview, not from re-filing the documents.

A practical note on **tag hygiene** for teams that do tag: keep tags as free text and mine them for aliases, but maintain the *closed* lists (types, predicates, tiers) in `vocabulary.md` only. If a tag is used often enough to matter, it becomes a vocabulary card the owner answers; it never becomes a key by accumulation.

---

## 7. Grounding, reification and the two layers

**Grounding.** Rule 1 forbids importing a list; it does not forbid anchoring your own definitions. Once a type has been derived from your questions, give its definition a source: a public standard where one fits (a person, an organisation, a project, an event and a to-do all have well-defined public meanings), the governing document where the domain defines the term (a *Real Decreto* is the best possible definition source for a statutory milestone, `03` Rule 5), or an explicit "home-grown, because…". Cite the standard *in the definition*; do not import its type list, property set or predicate names (`00` §3.4). The definitions travel with every extraction call, so `person` means the same thing on every page. Grounding is what makes that stable.

**Reification.** An edge holds a subject, an object, a guard, a validity window and a provenance. When a fact carries more than that — a decision has a decider, a date and possibly a successor; a claim has a source, an observation time, a confidence and a review status — it becomes an entity with edges of its own: the W3C *n-ary relations* pattern (`00` §3.4). Pattern C's `claims` table is this pattern applied wholesale (`01` §3.3). The test is simple: does the fact have attributes beyond guard, validity and provenance, or do other facts refer to it? If so, it is a node.

**Master and event.** Read the resulting types in two classes. Master data — people, organisations, roles, projects, policies, principal instruments — changes slowly and is what everything else points at. Event data — meetings, decisions, actions, amendments, observations, invoices — is dated and resolves *against* the masters, never against itself. Registers before events (`00` §5.3): the identity register is built and reviewed before event documents are ingested, because a register error is inherited by every fact downstream.

**The two layers.** Where the corpus spans domains, a **core layer** holds the relations that cross the whole organisation — typical examples, not a starting set: approval, role occupancy, substitution, prerequisite, supersession, amendment, scope — defined once with a fixed direction. Each **domain layer** adds five to ten predicates of its own. A domain may extend the core but never redefine a core predicate with different semantics (`00` Rule 9).

**Rule 11.** Every type and predicate carries a written definition with a source; a relation that needs more than guard, validity and provenance becomes a node; master data is registered before event data is ingested; and a domain extends the core without redefining it.

---

## 8. Testing an ontology before populating it

An ontology can be wrong before a single document has been extracted, and that is the cheapest moment to find out. Five checks, all runnable on `vocabulary.md` and the competency questions alone (Part 11 implements them):

1. **Coverage.** Every competency question mentions at least one type or alias, and the relation it needs exists as a predicate. A question nothing seeds on is either missing an alias or missing a type; a question whose relation is missing is the graph's reason to exist, unmodelled.
2. **Closure and size.** The lists are closed and within the bounds of Rule 2. A proposal with forty predicates has not finished the *canonicalise* step.
3. **Definition discipline.** Every entry has a one-sentence definition, a source, and (for predicates) a direction. No two predicates share a definition. No type is named `DOCUMENT`.
4. **Predicate concentration.** No predicate is expected to carry more than about a third of the edges; if one is, it is generic and must be weighted below the terminal threshold or split (`00` §8.2, Rule 33). Before extraction this is estimated from the sample's evidence counts.
5. **Round trip.** Take five answered competency questions and express each answer as a chain of the proposed predicates. If a step in the chain has no predicate, the ontology cannot answer the question it was derived from.

After a first slice of 10–30 entities is extracted (`00` Part 18 step 10), three more checks apply: unresolved endpoints at zero (`00` Rule 16), the reject log read for recurring off-list predicates, and the identity detectors' parked queue reviewed. Only then extract the corpus.

**Rule 12.** Lint the proposal against the questions before extracting anything. Coverage, closure, definitions, concentration and the round trip are minutes of work and catch the vocabulary bugs that otherwise surface as wrong answers with citations.

---

## 9. Living with it: change, drift and ownership

An ontology is versioned like code, because the graph is code (`00` Rule 66). Three kinds of change and how each is handled:

- **Adding.** A predicate or type is added when the reject log shows the same off-list item repeatedly (`00` Part 12) or a held-out question fails for lack of it. The addition goes through the same path as the original: definition, source, direction, owner's confirmation, a vocabulary card in `04`. Affected documents are re-extracted; the change is a new `prompt_version` in every output file.
- **Renaming and merging.** A rename is an alias, not a new entity (`00` Rule 15). A merge of two entities is a `merged_into` pointer after review, never a deletion (`00` Rule 19). Two predicates found to share a definition are merged by mapping one onto the other in the extraction files and rebuilding.
- **Deprecating.** A predicate is deprecated, not deleted: it stops being offered to extraction, existing edges keep their provenance, and the evals that depended on it are reviewed. Deleting rewrites history, and history is what a graph is trusted for (`00` Rule 21).

**Drift** is the failure to watch for. It arrives three ways: definitions that stop travelling with the extraction prompt (each call invents its own reading); aliases added from documents instead of questions (the seeding surface fills with jargon); and a "temporary" free-text field that becomes a key by accumulation (`05` lesson 9). The defences are structural: the prompt is generated from `vocabulary.md` and nothing else (`00` Rule 56); aliases carry their `origin`; and the closed lists live in one file with one owner.

**Ownership** is the cost the general manual's §1.1 calls "expensive to be right". Each type and predicate has a named owner who decides disputes about its definition; each document family has a named owner who receives contradiction and staleness reports (`00` Rules 60, 74). Where a term's meaning is contested between two areas, one of them is modelling wrongly, and the owner decides before both are populated (`00` Rule 9).

**Rule 13.** The ontology has a version, one file, one owner per entry, and a change path that ends in the owner's confirmation and a re-extraction. Definitions never change silently, aliases carry their origin, and nothing is deleted.

---

## 10. Anti-patterns

- Importing a public schema's type list as the ontology (Rule 1) — or refusing to cite a public standard in a definition because of it (Rule 11).
- Letting the builder write the competency questions (Rule 3).
- A model-drafted vocabulary extracted against before anyone confirmed it (Rule 6).
- Asking the model for the ontology with the documents but not the questions, or with a volume sample instead of a stratified one (Rule 8).
- Folder names as types, tags as predicates, front matter as definitions (Rule 9).
- Re-filing the corpus by hand before building instead of classifying by pattern (Rule 10).
- Definitions that a reviewer could not disagree with; two predicates with one meaning (Rule 5).
- Predicates without a written direction (Rule 4).
- `DOCUMENT` as an entity type; conditions in entity descriptions; roles and holders as one node.
- A generic predicate at full weight carrying half the edges (§8.2 of the general manual).
- Forty predicates on day one; one vocabulary per folder; one flat vocabulary for every domain.
- Adding a predicate because it appeared once, or because the model suggested it, without the card and the re-extraction (Rule 13).
- Deleting a deprecated predicate and its edges (Rule 13).
- Skipping the lint because "we will find out at extraction" (Rule 12) — extraction is the expensive place to find out.

---

## 11. Reference: a vocabulary linter

Runs the five pre-population checks of Part 8 on a proposal and a question set, and prints a report the owner can read. The sample proposal is the synthetic procurement vocabulary of `04`; it is an example of the *shape*, not a list to adopt (Rule 1). One defect is planted in the sample so the linter has something to find.

```python
"""Vocabulary linter: the five checks that can run before a single document is extracted.

Input: a proposal in the shape of vocabulary.md (here a dict) and the competency
questions. Output: a report and a non-zero exit code when a gate fails, so it can
sit in CI beside the retrieval evals (00 Rule 66).
"""
from __future__ import annotations

import re
import sys
import unicodedata

MAX_PREDICATES = 20          # 00 Rule 10; a radar keeps to 5-12 (01 Rule 4)
MAX_TYPES = 12
CONCENTRATION_WARN = 0.34    # a predicate expected to carry > ~1/3 of edges is generic (00 §8.2)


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


def lint(proposal: dict, questions: list[str], answered_chains: dict[str, list[str]]) -> tuple[list, list]:
    """Returns (failures, warnings). Each item is a one-line finding."""
    fails, warns = [], []
    types, preds, aliases = proposal["types"], proposal["predicates"], proposal["aliases"]

    # 2. closure and size
    if len(preds) > MAX_PREDICATES:
        fails.append(f"{len(preds)} predicates: the canonicalise step is not finished (max {MAX_PREDICATES})")
    if len(types) > MAX_TYPES:
        warns.append(f"{len(types)} entity types: check for near-synonyms")
    if "DOCUMENT" in {t.upper() for t in types}:
        fails.append("DOCUMENT is an entity type: documents are sources, not entities (01 Rule 5)")

    # 3. definition discipline
    for name, t in types.items():
        if len(t.get("definition", "").split()) < 5:
            fails.append(f"type {name}: definition too thin to disagree with")
        if not t.get("source"):
            fails.append(f"type {name}: no source for the definition (00 §3.4)")
    seen_defs = {}
    for name, p in preds.items():
        if not re.search(r"\w+\s*(→|->)\s*\w+", p.get("direction", "")):
            fails.append(f"predicate {name}: no written direction (Rule 4)")
        if len(p.get("definition", "").split()) < 4:
            fails.append(f"predicate {name}: definition too thin (Rule 5)")
        if not p.get("source"):
            fails.append(f"predicate {name}: no source for the definition")
        key = fold(p.get("definition", ""))
        if key in seen_defs:
            fails.append(f"predicates {seen_defs[key]} and {name} share a definition: one predicate (Rule 5)")
        seen_defs[key] = name

    # 4. predicate concentration, estimated from the sample's evidence counts
    total = sum(p.get("evidence_count", 0) for p in preds.values()) or 1
    for name, p in preds.items():
        share = p.get("evidence_count", 0) / total
        if share > CONCENTRATION_WARN and p.get("weight", 1.0) > 0.5:
            warns.append(f"predicate {name} would carry {share:.0%} of edges at weight {p.get('weight', 1.0)}: generic; weight it terminal or split it (00 Rules 33-34)")

    # 1. coverage: every question seeds on a type name or alias
    surface = {fold(n): n for n in types}
    for alias, target in aliases:
        surface[fold(alias)] = target
    for q in questions:
        qf = " " + fold(q) + " "
        qv = {v for tok in qf.split() for v in _variants(tok)}
        hit = any(f" {s} " in qf for s in surface) or any(
            (toks := [t for t in s.split() if len(t) > 3]) and sum(1 for t in toks if _variants(t) & qv) / len(toks) >= 0.6
            for s in surface)
        if not hit:
            fails.append(f"question seeds on nothing: «{q}» — add a question-phrase alias or a type")

    # 5. round trip: every answered chain uses only proposed predicates
    for q, chain in answered_chains.items():
        missing = [step for step in chain if step not in preds]
        if missing:
            fails.append(f"answer to «{q}» needs predicates not in the proposal: {missing}")

    # model-drafted items must be confirmed before extraction
    for item in proposal.get("model_drafted", []):
        if not item.get("confirmed"):
            warns.append(f"model-drafted predicate {item['predicate']} is unconfirmed: do not extract against it (Rule 6)")
    return fails, warns


# --------------------------------------------------------------------------- #
# Sample proposal: the synthetic procurement vocabulary of 04, with one planted defect.
# --------------------------------------------------------------------------- #
SAMPLE = {
    "types": {
        "POLICY": {"definition": "a rule in an instrument that conditions a purchase or a payment", "source": "home-grown: the framework contract defines it"},
        "ROLE": {"definition": "a post that approves, signs or substitutes, distinct from its holder", "source": "schema.org/Role"},
        "PERSON": {"definition": "a named human being appearing as holder, signatory or substitute", "source": "schema.org/Person"},
        "EVENT": {"definition": "a dated occurrence that triggers a consequence under a rule", "source": "schema.org/Event"},
    },
    "predicates": {
        "requiere_aprobacion_de": {"direction": "POLICY → ROLE", "definition": "the purchase needs the role's approval above a threshold", "source": "contrato marco §Aprobación", "evidence_count": 6},
        "aprobada_por": {"direction": "POLICY → ROLE", "definition": "the purchase is approved by the role at or below a threshold", "source": "contrato marco §Aprobación", "evidence_count": 5},
        "ocupado_por": {"direction": "ROLE → PERSON", "definition": "the person currently holds the post", "source": "organigrama", "evidence_count": 8},
        "sustituida_por": {"direction": "PERSON → PERSON", "definition": "the substitute covers the holder's functions within a window", "source": "delegaciones", "evidence_count": 3},
        "penalizada_por": {"direction": "POLICY → EVENT", "definition": "the event accrues a penalty under the rule", "source": "anexo II", "evidence_count": 4},
        # planted defect: a second predicate with the same meaning as aprobada_por
        "autorizada_por": {"direction": "POLICY → ROLE", "definition": "the purchase is approved by the role at or below a threshold", "source": "carta al proveedor", "evidence_count": 1},
    },
    "aliases": [("quién autoriza una compra", "POLICY"), ("puedo comprar", "POLICY"), ("compras", "POLICY"),
                ("responsable de compras", "ROLE"), ("penalización", "EVENT"), ("retraso", "EVENT")],
    "model_drafted": [{"predicate": "corresponde_a", "confirmed": False}],
}
QUESTIONS = [
    "¿Quién autoriza una compra de 12.000 euros?", "¿Quién aprueba una compra de 900 euros?",
    "¿Quién autoriza una compra en agosto?", "¿Qué penalización hay por retraso?",
    "¿Quién es el responsable de compras?", "¿Puedo comprar un portátil de 6.000 euros?",
    "¿Cuánto se paga por cada día de retraso?", "¿Quién sustituye a Marta Nieto?",
]
CHAINS = {
    "¿Quién autoriza una compra de 12.000 euros en agosto?": ["requiere_aprobacion_de", "ocupado_por", "sustituida_por"],
    "¿Qué penalización hay por retraso?": ["penalizada_por"],
}


def _test() -> int:
    fails, warns = lint(SAMPLE, QUESTIONS, CHAINS)
    print("FAILURES:" if fails else "FAILURES: none")
    for f in fails:
        print("  ✗", f)
    print("WARNINGS:" if warns else "WARNINGS: none")
    for w in warns:
        print("  !", w)
    ok = True
    # the planted defect must be found; the question about the substitute must miss (no alias for PERSON names yet)
    ok &= any("share a definition" in f for f in fails)
    ok &= any("Marta Nieto" in f for f in fails)
    ok &= any("corresponde_a" in w for w in warns)
    # a clean proposal passes
    clean = {**SAMPLE, "predicates": {k: v for k, v in SAMPLE["predicates"].items() if k != "autorizada_por"},
             "aliases": SAMPLE["aliases"] + [("marta nieto", "PERSON")], "model_drafted": []}
    f2, w2 = lint(clean, QUESTIONS, CHAINS)
    ok &= not f2
    print("\n" + ("SELF-TEST PASS" if ok else "SELF-TEST FAIL"))
    return 0 if ok else 1


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(_test())
```

```bash
python3 vocab_lint.py     # report on the sample, then the self-test
```

The linter deliberately knows nothing about the documents: it runs before extraction, on the proposal and the questions alone, which is the point of Part 8. The checks that need documents — unresolved endpoints, the reject log, the parked queue — belong to the build (`00` Part 18) and to the health report (`01` Part 10).

---

## 12. Glossary

**Ontology (in this family)** — the closed lists of entity types and directed predicates, each with a grounded definition, plus the aliases users use for them and the authority tiers of the documents; the contract between documents, extraction, store and questions.
**Competency questions** — the 15–30 real questions the graph must answer, written by users before the model; the specification and the first eval suite (Grüninger and Fox, 1995; Noy and McGuinness, 2001).
**Proposal** — a `vocabulary.md` with evidence and uncertainties that nobody has confirmed yet; never extracted against.
**Grounding** — citing a public standard or a governing document in a definition, without importing its list.
**Reification** — promoting a relation to an entity when it carries more than guard, validity and provenance (the W3C n-ary pattern).
**Core / domain layer** — organisation-wide predicates defined once, and the five to ten per document family that extend them.
**Master / event data** — slow-changing things everything points at, and dated records that resolve against them.
**Identity register** — one golden record per real-world thing with all its spellings; built and reviewed before events are ingested.
**Vocabulary card** — the product form of a proposed addition to the ontology: the off-list item, its evidence, a draft definition, and the owner's yes/no.
**Drift** — the silent divergence of what a type or predicate means across pages, prompts or time; prevented by definitions that travel with every call and a single owned file.
**Lint** — the five checks on a proposal that run before extraction: coverage, closure, definitions, concentration, round trip.

---

*The code block above was executed. This appendix adds no mechanism to the general manual; it collects its ontology rules in one place, adds the human-versus-model division of labour, the model's input list, the treatment of corpus structure, and a linter, and it follows `00-knowledge-graphs-general-manual.md` §0.4 wherever the two might disagree.*
