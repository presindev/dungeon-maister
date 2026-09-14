# Building the AI Radar Knowledge Base

**Instructions for Claude Code.** You are building the knowledge base described below. Read this whole document before writing code. Sections marked **Rule** are constraints on your output.

This manual is self-contained for *this* project and follows `00-knowledge-graphs-general-manual.md`; where the two disagree, §0.4 of that manual says which wins. Every example here is from this project. Do not import **vocabularies or example domains** from elsewhere — the general manual's mechanisms, yes; its example names, never (its Rule 1) **[v1.2]**.

---

## 0. The project

**Pattern C (aggregation), Part 2 of the general manual** **[v1.2]**. No walk; the store, ingestion and health tooling only, until a consumer is named.

**What it is.** A knowledge base of AI news, advances, model releases, regulation, and research, built from an ongoing intake of external sources. A wiki is generated for humans; a graph over it holds the structured relations.

**Who consumes it.** Several applications, now and later: chatbots, newsletters, generated manuals, dashboards. This is the defining constraint — **there is no single consumer whose needs define the schema.**

**What you are building.** The store, the ingestion path, and the health tooling. Retrieval comes later and only per consumer (§1).

**What you are not building.** A conversational assistant, a document-reading agent, or a prompt-injection layer. If those appear in the requirements, stop and ask; they belong to different projects with different manuals.

---

## 1. The gate: do not design retrieval yet

**Rule 1.** If no consumer has been named with five concrete questions it must answer, build only Parts 3–7 — the typed store with provenance and both time axes — and stop. A graph with no consumer is an ontology nothing validates. You will model plausibly, ship, and find the vocabulary answers no real question.

**Rule 2.** When asked to add retrieval, first ask which consumer goes first and what five questions it must answer. Recommend the cheapest one, not the most impressive. A newsletter that summarises a period exercises aggregation, delta, and provenance in one artefact and takes a week; a chatbot takes a quarter and hides which part of the graph is wrong.

**Rule 3.** Everything consumer-independent is safe to build now: entity types, provenance, both time axes, mentions, aliases. Everything that encodes an answer shape — scores, rankings, "importance", editorial groupings — is a projection and belongs to a consumer (Part 9).

---

## 2. What makes this project different from ordinary graph retrieval

Most graph-retrieval writing assumes a chain question: *given these facts, follow relations from A to B to C and return the endpoint*. That is not this project. Five differences drive every decision below.

**2.1 The questions are aggregations, not paths.** "What changed this quarter", "what is gaining traction", "which actors recur" are `GROUP BY` and set difference over time. A recursive traversal truncated to a handful of results is the wrong instrument, and building it first means modelling for the wrong question.

**2.2 The dominant relation is generic.** Most links between wiki elements are "this page mentions this thing". If mentions live in the same table as typed claims, they outnumber signal by an order of magnitude and dominate every ranking. The graph becomes a tag cloud wearing a graph's clothes.

**2.3 You do not control entity names.** `OpenAI`, `Open AI`, `OpenAI, Inc.` all arrive from the wild. Deriving an entity's identity from its name silently forks them (Part 5).

**2.4 Time has two axes.** When you *learned* something and when it *became true* are different facts, and a radar needs both (Part 4).

**2.5 Ingestion is automated, so review must be structural.** There is no human in the write path by default. The gate goes in the schema, not in a process document (Part 6).

---

## 3. Ontology

### 3.1 Procedure

1. Take 20–30 items already in the corpus and write down, by hand, what a reader would want to extract from each.
2. Recurring nouns become entity types; recurring verbs become predicates.
3. Close both lists. Write a one-line definition and a fixed direction for each predicate.
4. Stop when 90% of the sample is expressible. Log the rest as known gaps; do not model them.

The result is a **proposal**, not a schema: get it corrected by someone who knows the domain before ingesting (general manual Rule 8); step 4 of Part 12 is where it is usually found to be wrong **[v1.2]**.

**Rule 4.** Keep the predicate list closed and small — five to twelve typed predicates plus mentions. A radar's temptation is an open predicate set because the world is varied. Resist it: you cannot `GROUP BY` a vocabulary that grows every month.

### 3.2 An illustration, not a starting set

**The vocabulary below is an example of the *shape* the output takes, not a list to adopt.** Derive yours from §3.1 against this corpus. No vocabulary from any manual, reference implementation, or example is a starting set: a borrowed vocabulary models someone else's domain, answers this one's questions badly, and looks plausible enough that nobody notices for months. If you find yourself reaching for a vocabulary you have seen elsewhere, run the derivation procedure instead. Derive the *list* here; then ground each type's *definition* in a public standard where one exists — an organisation, a person, an event, a publication all have well-defined meanings — and write "home-grown, because…" where none does. A borrowed list models the wrong domain; an ungrounded definition drifts across twenty thousand pages (general manual §3.4) **[v1.2]**.

Entity types: `ORG`, `PERSON`, `MODEL`, `PRODUCT`, `TOPIC`, `REGULATION`, `PUBLICATION`, `EVENT`.

Typed predicates: `released`, `acquired`, `leads`, `partners_with`, `competes_with`, `applies_from`, `supersedes`, `funded_by`.

Test each candidate predicate with: *would I ever want a count, a trend, or a delta of this?* If not, it is a mention, not a claim.

**Rule 5.** Never make `DOCUMENT` an entity type. Documents are where claims came from; they belong in `sources` and `pages`, which have different columns and a different lifecycle. Mixing them into `entities` makes your aggregations count articles as if they were actors.

### 3.3 Claims, not edges

A radar's assertions need more than subject–predicate–object: who said so, when you learned it, how confident, and whether a human approved. The mental model is not *the graph knows X* but *this source asserted X on this date and a reviewer accepted it*.

**[v1.1]** This is the *n-ary relations* pattern from ontology engineering applied wholesale: a relation that carries attributes beyond its two endpoints — source, observation time, confidence, review status — is promoted to a record of its own. Naming it matters when a consumer asks why the radar has claims rather than edges: because an edge has nowhere to put "says who, since when, and did anyone check".

---

## 4. Two time axes

- `observed_at` — when the radar learned the fact. Monotonic, never revised. This is the radar's own axis.
- `valid_from` / `valid_to` — when the fact is or was true in the world. Correctable, can be future-dated.

| Question | Axis |
|---|---|
| What did we learn in Q2? | `observed_at` |
| What was in force in Q2? | `valid_from` / `valid_to` |
| What did we believe in Q2 that turned out wrong? | both |

**Rule 6.** Never overwrite a claim to correct it. Insert the correction with a new `observed_at` and let the original stand with its original source. A radar whose history is editable cannot answer the third question, and that question is where a radar earns institutional trust.

**Rule 7.** Aggregate on `observed_at` by default, because that is what "this quarter's radar" means — and state the axis explicitly in every query and every consumer-facing artefact. Otherwise a newsletter silently mixes "announced in Q2" with "effective in Q2".

---

## 5. Entity resolution

### 5.1 Why name-derived identity breaks here

Deriving an id from a normalised name gives free cross-document resolution *when you control the names*. You do not. Normalisation that strips punctuation merges `OpenAI` and `OpenAI, Inc.` and leaves `Open AI` as a separate node with its own edges. The graph looks populated and does not connect — and nothing in the output says so.

**Rule 8.** Conservative normalisation for **identity**, aggressive normalisation for **detection**. Create ids conservatively; detect collisions aggressively; route every collision to review. Never auto-merge on a fuzzy match — merging `Mistral AI` into `Mistral` is fine until the day `Mistral` is a different company.

### 5.2 Two detectors that need no model

**Name clash.** Strip spacing and punctuation entirely, look for exact matches among surviving nodes. On the test corpus this catches `OpenAI == Open AI` immediately.

**Always-together co-occurrence.** Two entities appearing on the same pages and never separately are probably one entity. Falls out of the mentions table for free.

**Rule 9.** Resolution detectors produce a review queue, never a merge. Both are heuristics, and the second is noisy at low page counts — on the test corpus it flags two genuinely distinct topics that happen to co-occur. A reported false positive costs a reviewer ten seconds; an auto-applied one fuses two topics forever.

**Rule 10.** Re-run detection on every ingest. Resolution improves as the corpus grows, so it is not a build step. Keep `merged_into` as the record rather than deleting nodes, and rebuild derived projections after a merge.

---

## 6. The review gate

Automated ingestion with no gate means one extraction error becomes permanent, sourced, authoritative-looking context for every consumer — including published artefacts. A hallucinated claim reaches a newsletter with a citation.

Three parts, all structural:

1. `status` on claims, defaulting to `proposed`.
2. A `facts` view filtering to `approved`. Every consumer query reads the view.
3. A backlog metric in the health report, so an unreviewed queue is visible rather than quietly growing.

**Rule 11.** No consumer query may reference `claims` directly. Treat a bare `FROM claims` in consumer code as a defect, the way you would treat a missing auth check.

**Rule 12.** Auto-approve only where extraction is mechanical and failure is benign: mentions, and claims from a system of record you already trust. Judgement-bearing claims from prose stay queued. A model's confidence score is not a review.

**[v1.1] Evidence quotes: faster review, not wider auto-approval.** Require every extracted claim to carry a verbatim quote from its source, and have the build re-read the source and reject the claim if the quote is not found word for word. The model still chooses the predicate, but it cannot invent the evidence, and a claim whose source later changes fails the check on the next ingest and is flagged instead of silently standing. This does not make prose claims auto-approvable — Rule 12 holds — but it removes the hallucinated-evidence case from the review queue, so the reviewer's time goes to judgement rather than fact-checking. The mechanism comes from the public `graph-memory-starter` reference, where a distilled index entry with no verifiable quote is dropped at build time.

**[v1.2] The reject log.** Anything off the closed lists — an unknown predicate, an unknown type, a name the alias table cannot resolve — goes to a reject log with the chunk and the sentence, never to `claims`: *AI proposes; code decides what is written*. Review it like the queue (general manual Part 12). A predicate rejected fifty times is a vocabulary gap; a name parked fifty times is a resolution gap. Of the three project manuals this is the one with fully automated ingestion, so it is where the reject log matters most.

**Rule 13.** Report review *latency*, not just queue depth. If nobody reviews, the honest response is to narrow ingestion scope, not to widen auto-approval.

---

## 7. The store

Five shapes, five tables. Tested schema:

```sql
-- Radar knowledge graph. Five tables, because the facts have five shapes.
-- Differences from the general manual's Pattern A/B store (00 Part 4) are deliberate and load-bearing:
--   * claims carry status, so the review gate is structural, not procedural
--   * observation time and validity time are separate columns
--   * mentions are their own table, not low-weight edges
--   * sources are first-class, because external claims contradict each other

CREATE TABLE sources (
  id           TEXT PRIMARY KEY,
  url          TEXT,
  publisher    TEXT,
  published_at TEXT,          -- when the world said it
  captured_at  TEXT,          -- when the radar saw it
  tier         TEXT           -- primary | secondary | aggregator (three ordered levels; map to integers 1-3 in the precedence code)
);

CREATE TABLE pages (           -- the wiki, the human-facing artefact
  slug       TEXT PRIMARY KEY,
  title      TEXT,
  updated_at TEXT
);

CREATE TABLE entities (
  id         TEXT PRIMARY KEY,   -- uuid5(type + normalised name)
  name       TEXT,
  type       TEXT,
  merged_into TEXT,              -- non-null = this node was resolved away
  first_seen TEXT,
  last_seen  TEXT
);

CREATE TABLE aliases (
  entity_id TEXT,
  alias     TEXT,
  norm      TEXT,                -- aggressively normalised, for collision detection
  origin    TEXT                 -- extracted | curated (no `kind`: this store has no seeding; origin is the axis a radar needs)
);

CREATE TABLE claims (
  id          INTEGER PRIMARY KEY,
  subject_id  TEXT,
  predicate   TEXT,
  object_id   TEXT,
  value       TEXT,              -- for literal-valued claims
  observed_at TEXT,              -- when the radar learned it   <- radar axis
  valid_from  TEXT,              -- when it became true         <- policy axis
  valid_to    TEXT,
  source_id   TEXT,
  page_slug   TEXT,
  confidence  REAL,
  evidence    TEXT,              -- verbatim quote from the source; re-verified on every ingest
  status      TEXT DEFAULT 'proposed'   -- proposed | approved | rejected
);

CREATE TABLE mentions (          -- page co-occurrence, never an assertion
  page_slug   TEXT,
  entity_id   TEXT,
  count       INTEGER,
  observed_at TEXT
);

CREATE INDEX idx_claims_status ON claims(status, predicate);
CREATE INDEX idx_claims_obs    ON claims(observed_at);
CREATE INDEX idx_mentions_ent  ON mentions(entity_id, observed_at);
CREATE INDEX idx_aliases_norm  ON aliases(norm);

-- Everything a consumer reads goes through this view. Nothing else.
CREATE VIEW facts AS
  SELECT c.*, s.publisher, s.tier, s.url
  FROM claims c LEFT JOIN sources s ON s.id = c.source_id
  WHERE c.status = 'approved';
```

Design points worth preserving:

- **`sources.tier`** distinguishes a primary source from an aggregator; it is what makes precedence resolvable (Part 8).
- **`published_at` vs `captured_at`** — the same two-axis logic as claims, one level up.
- **`aliases.origin`** separates curated from extracted, so you can trust the first and audit the second.
- **`mentions` has no predicate**, because it asserts nothing.

**Rule 14.** Mentions get their own table, with a count and no predicate. Four reasons: they outnumber claims by orders of magnitude; they assert nothing; their value *is* the count and the date, which a relation row has nowhere to put; and they need no review, so separating the tables separates the workflows.

**Rule 15.** Version the extraction output and the schema; treat the database as disposable and rebuildable. You will re-run resolution and re-derive projections repeatedly, and a rebuildable index in version control is a merge conflict waiting to happen.

---

## 8. Contradiction and precedence

External sources disagree, and the graph *should* record that they did. What must not happen is both being served with equal authority.

Written precedence order:

1. **Source tier** — primary over secondary over aggregator.
2. **Recency of observation** — a later observation of the same claim supersedes an earlier one.
3. **Confidence** — last, and only as a tiebreak.

**Rule 16.** Precedence is a written policy implemented in one place, not an implicit `ORDER BY` scattered through consumers. Surface the losing claim to consumers that can show it: a chatbot should be able to say the sources disagree and name them. Silently dropping the loser makes the graph look certain about something contested.

**Rule 17.** Detect contradictions in CI, not at read time. A conflict discovered while a consumer is rendering is a conflict discovered too late.

---

## 9. Query patterns and projections

Five patterns cover most consumers. Tested:

```python
"""Radar query patterns. These are the questions a radar actually gets asked.

Note what is absent: a recursive chain walk. Pattern 5 is the closest thing,
and it exists to serve a chatbot consumer, not the radar itself.
"""
import sqlite3
import sys
from pathlib import Path

DB = Path(__file__).resolve().parent / "radar.db"
PERIOD = "substr(observed_at, 1, 7)"        # month; swap for quarter as needed
SPLIT = "2026-05"                            # the trend query's half-way point; a parameter, not a constant (Rule 18)


def show(title, rows, headers):
    print(f"\n=== {title}")
    if not rows:
        print("  (nothing)")
        return
    widths = [max(len(str(h)), max(len(str(r[i])) for r in rows))
              for i, h in enumerate(headers)]
    print("  " + "  ".join(str(h).ljust(w) for h, w in zip(headers, widths)))
    for r in rows:
        print("  " + "  ".join(str(c).ljust(w) for c, w in zip(r, widths)))


def main():
    db = sqlite3.connect(DB)

    # 1. VOLUME - what the corpus is about, per period. The radar's baseline.
    show("1. attention by period (mentions)", db.execute(f"""
        SELECT {PERIOD} AS period, e.name, e.type, SUM(m.count) AS weight
        FROM mentions m JOIN entities e ON e.id = m.entity_id
        GROUP BY period, e.id
        HAVING weight >= 5
        ORDER BY period, weight DESC
    """).fetchall(), ["period", "entity", "type", "weight"])

    # 2. DELTA - what is new this period versus everything before it.
    #    This is the single most valuable radar query and it is pure set difference.
    show("2. newly appearing entities per period", db.execute(f"""
        SELECT {PERIOD} AS period, e.name, e.type
        FROM mentions m JOIN entities e ON e.id = m.entity_id
        GROUP BY period, e.id
        HAVING period = (SELECT MIN(substr(m2.observed_at,1,7))
                         FROM mentions m2 WHERE m2.entity_id = e.id)
        ORDER BY period
    """).fetchall(), ["period", "entity", "type"])

    # 3. TREND - direction of travel, not presence.
    show("3. trend: first half vs second half", db.execute("""
        SELECT e.name,
               SUM(CASE WHEN m.observed_at < ? THEN m.count ELSE 0 END) AS h1,
               SUM(CASE WHEN m.observed_at >= ? THEN m.count ELSE 0 END) AS h2,
               SUM(CASE WHEN m.observed_at >= ? THEN m.count ELSE -m.count END) AS delta
        FROM mentions m JOIN entities e ON e.id = m.entity_id
        GROUP BY e.id
        ORDER BY delta DESC
    """, (SPLIT, SPLIT, SPLIT)).fetchall(), ["entity", "H1", "H2", "delta"])

    # 4. CO-OCCURRENCE - the structure a radar reveals that a document cannot.
    show("4. entities appearing together on pages", db.execute("""
        SELECT e1.name, e2.name, COUNT(*) AS pages, SUM(MIN(m1.count, m2.count)) AS strength
        FROM mentions m1
        JOIN mentions m2 ON m1.page_slug = m2.page_slug AND m1.entity_id < m2.entity_id
        JOIN entities e1 ON e1.id = m1.entity_id
        JOIN entities e2 ON e2.id = m2.entity_id
        GROUP BY m1.entity_id, m2.entity_id
        HAVING pages >= 2 OR strength >= 6
        ORDER BY strength DESC LIMIT 8
    """).fetchall(), ["entity A", "entity B", "pages", "strength"])

    # 5. NEIGHBOURHOOD - one hop of approved claims. For a chatbot consumer.
    #    Reads the `facts` view, so proposed claims cannot leak.
    show("5. approved claims about one entity", db.execute("""
        SELECT s.name, f.predicate, COALESCE(o.name, f.value, '-') AS object,
               f.valid_from, f.publisher, f.confidence
        FROM facts f
        JOIN entities s ON s.id = f.subject_id
        LEFT JOIN entities o ON o.id = f.object_id
        WHERE s.name LIKE ? OR o.name LIKE ?
        ORDER BY f.confidence DESC
    """, ("%AI Act%", "%AI Act%")).fetchall(),
         ["subject", "predicate", "object", "valid_from", "publisher", "conf"])


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    main()
```

- **Attention by period** — the baseline: what the corpus is about, per period, by mention weight.
- **Delta** — entities appearing for the first time in a period. The single most valuable radar query, and pure set difference. A newsletter is mostly made of this.
- **Trend** — direction of travel rather than presence. On the test corpus, one topic rises 7 → 25 while another falls 22 → 6 across the halves; presence-based queries cannot see this.
- **Co-occurrence** — the structure a radar reveals that no single document contains. Doubles as a resolution detector.
- **Neighbourhood** — one hop of approved claims about an entity, reading the `facts` view. The bridge to a conversational consumer.

**Rule 18.** Parameterise the period grain. Consumers will want month, quarter, and half-year over the same data; a hardcoded grain forces a rewrite per consumer.

### Projections

One projection per consumer, each reading the `facts` view and the mentions table. Do not build a shared "get the facts" helper — it becomes a lowest common denominator that every consumer works around.

| Consumer | Projection |
|---|---|
| Chatbot | Neighbourhood claims plus provenance, budgeted for a prompt |
| Newsletter | Period delta plus trend, top-N with source links |
| Manual or report | Entities of one type with approved claims, ordered editorially |
| Dashboard | Time series per entity at a chosen grain |

**Rule 19.** Projections are read-only and derived. A projection may not write back — not a score, not a ranking, not a cached summary. The moment it does, one consumer's interpretation becomes every consumer's fact.

**Rule 20.** Each projection owns its rendering and its budget. A chatbot needs a few hundred tokens; a newsletter needs a period of deltas. Sharing a renderer means both get the wrong size.

---

## 10. Health checks are the eval suite

With no consumer there are no user questions to evaluate against, so structural checks stand in. Tested, with CI gates:

```python
"""Graph health report. Runs without a consumer, so it works from day one.

A radar has no user questions to eval against yet, so these six checks stand in
for a retrieval eval suite. Each one maps to a way the graph silently rots.
Exit code is non-zero when a gate fails, so this belongs in CI.
"""
import sqlite3
import sys
from pathlib import Path

DB = Path(__file__).resolve().parent / "radar.db"
GATES = {"collisions": 0, "orphan_pct": 40.0, "generic_pct": 70.0}


def main():
    db = sqlite3.connect(DB)
    failures = []

    # 1. RESOLUTION COLLISIONS - two nodes that are probably one entity.
    #    Signal A: normalised names differ only by spacing or punctuation.
    print("1. resolution collisions (aggressive-normalised name clashes)")
    collisions = db.execute("""
        SELECT a.name, b.name FROM entities a JOIN entities b
          ON a.id < b.id
         AND REPLACE(REPLACE(LOWER(a.name),' ',''),'-','')
           = REPLACE(REPLACE(LOWER(b.name),' ',''),'-','')
        WHERE a.merged_into IS NULL AND b.merged_into IS NULL
    """).fetchall()
    for a, b in collisions:
        print(f"   CLASH  {a}  ==  {b}")
    print(f"   {len(collisions)} found")

    #    Signal B: entities that only ever appear together are suspicious.
    #    Co-occurrence doubles as a duplicate detector.
    print("\n2. suspected duplicates (always co-occur, never apart)")
    suspects = db.execute("""
        WITH pair AS (
          SELECT m1.entity_id a, m2.entity_id b, COUNT(*) together
          FROM mentions m1 JOIN mentions m2
            ON m1.page_slug = m2.page_slug AND m1.entity_id < m2.entity_id
          GROUP BY 1,2),
        total AS (SELECT entity_id, COUNT(*) pages FROM mentions GROUP BY 1)
        SELECT e1.name, e2.name, p.together
        FROM pair p
        JOIN total t1 ON t1.entity_id = p.a JOIN total t2 ON t2.entity_id = p.b
        JOIN entities e1 ON e1.id = p.a JOIN entities e2 ON e2.id = p.b
        WHERE p.together = t1.pages AND p.together = t2.pages
    """).fetchall()
    for a, b, n in suspects:
        print(f"   SUSPECT  {a}  ~  {b}  (co-occur on all {n} of their pages)")
    print(f"   {len(suspects)} found")

    # 3. ORPHANS - mentioned but never the subject or object of a claim.
    #    A high rate means the graph is a tag cloud, not a graph.
    total, orphans = db.execute("""
        SELECT COUNT(*),
               SUM(CASE WHEN NOT EXISTS (
                     SELECT 1 FROM claims c
                     WHERE c.subject_id = e.id OR c.object_id = e.id) THEN 1 ELSE 0 END)
        FROM entities e WHERE e.merged_into IS NULL
    """).fetchone()
    orphan_pct = 100.0 * (orphans or 0) / total if total else 0.0   # a day-one radar has no entities yet
    print(f"\n3. orphan entities: {orphans}/{total} = {orphan_pct:.0f}% "
          f"(gate: <{GATES['orphan_pct']:.0f}%)")
    for (name,) in db.execute("""
        SELECT name FROM entities e WHERE merged_into IS NULL AND NOT EXISTS
          (SELECT 1 FROM claims c WHERE c.subject_id=e.id OR c.object_id=e.id)
        ORDER BY name LIMIT 6""").fetchall():
        print(f"   orphan  {name}")

    # 4. PREDICATE MIX - generic predicates crowd out informative ones.
    print("\n4. predicate mix (approved claims)")
    rows = db.execute("""SELECT predicate, COUNT(*) FROM facts
                         GROUP BY 1 ORDER BY 2 DESC""").fetchall()
    n_claims = sum(c for _, c in rows) or 1
    for p, c in rows:
        print(f"   {p:<16} {c:>3}  {100*c/n_claims:>3.0f}%")

    # 5. CONTRADICTIONS - same subject and predicate, different VALUE (object or
    #    literal). The first version compared valid_from instead and missed
    #    "headquartered in Paris" vs "headquartered in London" outright.
    print("\n5. contradictions among approved claims")
    contras = db.execute("""
        SELECT e.name, a.predicate,
               COALESCE(oa.name, a.value, '-'), a.valid_from, a.publisher, a.confidence,
               COALESCE(ob.name, b.value, '-'), b.valid_from, b.publisher, b.confidence
        FROM facts a JOIN facts b
          ON a.subject_id = b.subject_id AND a.predicate = b.predicate AND a.id < b.id
         AND IFNULL(a.object_id, a.value) IS NOT IFNULL(b.object_id, b.value)
        JOIN entities e ON e.id = a.subject_id
        LEFT JOIN entities oa ON oa.id = a.object_id
        LEFT JOIN entities ob ON ob.id = b.object_id
    """).fetchall()
    for name, pred, v1, vf1, pub1, c1, v2, vf2, pub2, c2 in contras:
        print(f"   CONFLICT  {name} {pred}:")
        print(f"             {v1}  since {vf1}  {pub1} (conf {c1})")
        print(f"             {v2}  since {vf2}  {pub2} (conf {c2})")
    print(f"   {len(contras)} found")

    # 6. REVIEW BACKLOG - the gate that keeps unreviewed extraction out.
    print("\n6. review queue")
    for status, n in db.execute("SELECT status, COUNT(*) FROM claims GROUP BY 1"):
        print(f"   {status:<10} {n}")
    stale = db.execute("""SELECT COUNT(*) FROM claims
                          WHERE status='proposed' AND observed_at < date('now','-1 month')""").fetchone()[0]
    print(f"   proposed and older than a month: {stale}")

    # Gates
    if len(collisions) > GATES["collisions"]:
        failures.append(f"{len(collisions)} resolution collisions")
    if orphan_pct > GATES["orphan_pct"]:
        failures.append(f"orphan rate {orphan_pct:.0f}%")
    top_pct = 100.0 * rows[0][1] / n_claims if rows else 0
    if top_pct > GATES["generic_pct"]:
        failures.append(f"predicate concentration {top_pct:.0f}%")

    print("\n" + ("FAIL: " + "; ".join(failures) if failures else "PASS: all gates green"))
    return 1 if failures else 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
```

| Check | What a bad number means |
|---|---|
| Resolution collisions | Forked entities; connections that do not exist. **Gate at zero.** |
| Suspected duplicates | Review queue, not a failure. Expect false positives. |
| Orphan rate | Entities mentioned but never in a claim. High = tag cloud, not graph. |
| Predicate mix | One predicate dominating means the vocabulary is not earning its keep. |
| Contradictions | Not a bug in itself; a bug if unresolved by policy (Part 8). |
| Review backlog | A governance failure with a graph-shaped symptom. |

Note that a forked entity appears both as a collision and as an orphan — the same defect from two angles. That redundancy is deliberate; the failure is silent enough to deserve two detectors.

**Rule 21.** Run this in CI on every ingest and fail the build on the collision gate. A radar degrades continuously rather than breaking, so the only defence is a gate that runs without being asked.

**Rule 22.** When the first consumer arrives, add its real questions as retrieval evals and **keep** these health checks. They test different things: health checks catch rot, retrieval evals catch wrong answers.

---

## 11. Anti-patterns

- **Designing retrieval before a consumer exists.** The vocabulary ends up validated by nobody.
- **Building a chain traversal for a radar.** Right instrument, wrong question.
- **Mentions as ordinary edges.** Generic relations dominate every ranking.
- **Auto-merging fuzzy entity matches.** Two entities silently fused forever.
- **Name-derived identity for external entities.** Invisible forks.
- **One time column.** Trend analysis and back-dated corrections become indistinguishable.
- **Editing claims to correct them.** Destroys the "what did we believe then" question.
- **Auto-committing extracted claims.** One hallucination reaches a published newsletter with a citation.
- **`FROM claims` in consumer code.** Bypasses the review gate.
- **Dropping the losing side of a contradiction.** The graph looks certain about something contested.
- **Interpretations stored at ingest time.** Scores no later consumer can revise.
- **A shared projection for all consumers.** Lowest common denominator.
- **An open predicate vocabulary.** Aggregation becomes impossible.
- **`DOCUMENT` as an entity type.** Aggregations count articles as actors.

---

## 12. Build order

1. Fix entity types and the closed predicate list (Part 3).
2. Build the five tables with both time axes, `status`, `tier`, and the `facts` view.
3. Ingest a small slice — twenty pages — with full provenance.
4. Run the health report. Fix every collision. Expect the vocabulary to be wrong here; this is the cheapest moment to find out.
5. Wire the review queue and process a backlog once by hand, to learn what extraction gets wrong on this corpus.
6. Write the precedence policy and implement contradiction detection in CI.
7. **Stop.** Do not build retrieval until a consumer is named (Rule 1).
8. When one is: build one projection for it, add its real questions as evals, keep the health checks.
9. Scale ingestion only once the health gates are green and the queue is being processed.
10. Add consumers one at a time, each with its own projection.

---

## 13. Glossary

**Claim** — a typed relation plus source, both time axes, confidence, and review status.
**Mention** — weighted page–entity co-occurrence that asserts nothing; its own table.
**Observation time** — when the radar learned something. Monotonic, never revised.
**Validity time** — when something is true in the world. Correctable, can be future-dated.
**Resolution collision** — two nodes that are probably one entity; detected aggressively, merged only by review.
**Review gate** — `status` plus the `facts` view. Structural, not procedural.
**Projection** — a consumer-specific, read-only derivation.
**Precedence policy** — the written order resolving contradictions between sources.
**Health check** — a structural eval that runs without a consumer.

---

*Every code block above was executed against a synthetic corpus of this project's shape (not included here); the health gates fire correctly, and in v1.2 the contradiction detector was found to compare dates rather than values and was fixed, as were the empty-store division and the hard-coded staleness date. Reproduce before trusting. Derived from the MIT-licensed `graph-memory-starter` (Glitch Cat Club, read at commit 496a6e9, 2026-09-08): the three-table store, name-derived entity ids, the seed-then-walk shape (replaced here by projections, Part 9), hook delivery, and — in [v1.1] — the no-quote-no-entry evidence gate and the deferred write path. Guards on edges, directional discipline, terminal predicates, two-pass folded seeding, the review gate and every output contract are this family's own; `00-knowledge-graphs-general-manual.md` Appendix D lists the divergences. Where this manual and the general manual disagree, §0.4 of the general manual says which wins.*
