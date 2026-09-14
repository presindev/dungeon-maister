# Lessons: retrieval over document knowledge graphs

> Distilled from redesigning the retrieval of OKF (Ágora / Naturgy) on 2026-08-22 (plus a final re-sweep on
> 2026-08-24) over the GNL PC-1015 corpus (contracts, 380 documents) and the settlement corpus (30 documents),
> cross-read with `00-knowledge-graphs-general-manual.md` and `02-sharepoint-document-router.md`. Every lesson
> carries its measured evidence. Meant to be re-read BEFORE building the next graph knowledge base. The result
> that backs them: GNL **p@1 0%→84% / p@3 8%→100%**, settlement **96%→100%**, without touching the model or
> adding infrastructure.
>
> Cumulative GNL ladder, p@1/p@3, in the order the levers were applied: 0/8 → 12/48 (boosts, lesson 7)
> → 24/76 (authority, lesson 4) → 76/92 (satellite routing, lesson 5) → 84/100 (centre of the plateau, 14b).
> Section G (2026-09-08) adds the external material; section H, what the v1.2 cross-review of the manual changed.
> Attribution for the family: see `00` Appendix C. References of the form "Rule N of the general manual" point to `00`.
> Translated from the Spanish original on 2026-09-08; the Spanish text is kept in the session backup.

---

## A. Before building

**1. Diagnose the failure; do not assume you need more graph.** Measure the **rank of the expected document**.
If it is retrieved but does not reach the top, the problem is **ranking / dilution**, not recall, and a
multi-hop traversal graph will NOT fix it. In GNL the correct contract was retrieved in **25/25** queries, at an
average rank of **9**: all the work was lifting it, not finding it. Classify ~30 failures into the general
manual's three buckets (§1.3): (1) retrieved the right source but ranked or applied it wrong — buried under
look-alike documents, or a threshold, date or authority misapplied — → authority, typed precedence and guards,
not traversal; (2) failed to retrieve a source that shares no vocabulary with the question → graph traversal,
and little else fixes it; (3) misunderstood the question / chunking. In GNL the dominant failure was bucket 1 in
its ranking form, and it was fixed without traversal.

**2. Name the pattern.** Does the graph **answer** (inject facts) or **route** (say which documents to open)?
OKF is a **router** (Pattern B): its success is measured as **document selection** (precision and recall over
ids), not as answer quality. That decides the metric and the output contract. p@k measures precision; it is
used here because recall was already 25/25 (lesson 1). If recall is not 100%, that is the defect to fix first
(Rule 64 of the general manual).

**3. Measure before discarding a technique.** I parked the "typed graph" (Phase 3) on the reasoning "there are
no multi-hop questions, so it adds nothing". **It was the biggest lever**: measured, it tripled p@1 (24%→76%).
The mistake was conflating "typed graph" with "multi-hop": a typed graph also serves **precedence** (principal
versus satellite), which is not multi-hop. Rule: a design hypothesis that is cheap to measure is measured, not
argued.

---

## B. The levers that actually moved the needle (in order of impact)

**4. Authority per document >> sophisticated fusion.** In document corpora the dominant noise is **operational
documents that share vocabulary** with the authoritative instrument (invoices, notices, letters, reports) and
bury it because they are short and dense. Classifying each document's **authority** (core / supporting /
peripheral) and multiplying the score by it removed **all** peripheral leakage from the top 3 (17%→0%) and took
GNL to 24%/76%. It is deterministic, has no LLM in the read path, and is a **no-op** where there is no noise
(settlement untouched).

**5. Typed principal↔satellite routing.** The failure left after authority is **core-versus-core**: exhibits,
amendments, annexes, side letters and guarantees of the contract itself beat the **principal instrument**. The
router's rule (a satellite *modifies* the principal, it does not *replace* it → the principal goes first)
demotes the satellites and lifts the SPA: **24%→76% p@1**. It is the "typed graph" in its cheapest form: the
satellite→principal relation is derived by slug and type pattern, **without LLM extraction**.

**6. Propagation (PPR / multi-hop) did not help at this scale.** Personalised PageRank over the "related" edges,
seeded by the lexical top-k, moved p@1 from 24% to only 28%. The useful signal was the **typed** one, not the
topological one. Corollary: do not invest in PPR or communities until real questions demand it (bucket 2).

**7. Short-document bias: watch the title boost and length normalisation.** A high `title_boost` (6×) let a
short letter with the term in its title jump over the contract; lowering it to 1 lifted GNL from 12%/48% to
24%/76% **and** settlement to 100%/100%. A high BM25 `b` penalises the long document, which is usually the
authoritative one → lower it (0.3→0.1). The **chunk-level score** is the real signal for detail and clause
questions (the document summary is generic); raising its weight (1→6) lifted p@3 from 28% to 76%.

---

## C. Scoring and fusion discipline

**8. Never fuse the graph score with the semantic-search score.** Incompatible scales: a plausible paragraph
(high cosine) would end up beating an exact rule. Use the graph as a **re-rank multiplier** or as **rank
fusion**, never as an addend of the same number. Fusing lexical and dense, YES, but **by rank (RRF)**, not by
raw score (BM25 is unbounded and cosine lives in [-1, 1]). (Compatible with Rule 7 of the general manual: what is
forbidden is adding graph nearness and cosine; authority and satellite are *precedence* applied as a filter or a
multiplier, and the manual says so as of v1.2.)

**9. Classify into a CLOSED vocabulary; never rank on the LLM's free text.** The `doc_type` the LLM generated at
build time had **150+** near-duplicate values with mojibake ("carta", "letter", "carta comercial"…): useless as
a key. Authority is decided by a **closed three-level classifier** by pattern, not by the open field. If the
build bakes in a field, let it be the closed, reviewed level, not the raw label.

**10. Every lever configurable by environment, with a safe default.** Every lever (authority, penalty, boosts,
fusion, routing) is an environment variable with a default that is a **no-op where it does not apply** and
**reversible**. That is what allows an honest A/B (`X=off` vs `X=on`) and a production rollback without a
redeploy.

---

## D. Evaluation (where credibility is won or lost)

**11. Assert on IDENTIFIERS, not on answer text.** It isolates retrieval from LLM variance and turns every
failure into a precise diagnosis (which document came out instead of which).

**12. Include DECOYS (the absent set), not only the expected set.** The present set proves you find; the
`must_not` set proves you **suppress** noise without regression. I added a **peripheral leakage** metric (% of
top-3 slots taken by operational documents) that quantified half of the work p@k cannot see (17%→0%).

**13. Measure on ≥ 2 corpora to detect overfitting.** A change that lifts the problem corpus **and is a no-op (or
an improvement) on the other** can be trusted; one that helps only one is suspect of being tuned to that eval.
Here every lever was validated on GNL **and** settlement; settlement went from 96% to 100% with the same changes
→ confidence.

**14. Be honest about overfitting (Rule 67 of the general manual).** Sweeping knobs on the same set you evaluate
on OVERFITS. Prefer **principled** rules (for example "a side letter is a satellite") that are no-ops outside
their case, and **declare** any adjustment made after seeing the failures. Re-validate at scale when more
annotated data arrives.

**14b. Leave the default in the CENTRE of its plateau, not on the edge (2026-08-24).** A final re-sweep — with
ALL the levers already in place — found three defaults sitting on the edge of their robust plateau:
`satellite_penalty=0.5` (the plateau was 0.1–0.4; 0.45+ already degraded), `auth_supporting=0.6` (the first
value that dropped; 0.4–0.5 was flat) and `chunk_weight=6` (the plateau began at 10). Moving them to the centre
(0.3 / 0.5 / 10) not only lifted GNL **p@1 76→84 and p@3 92→100** (no-op on settlement) but left the defaults
**more robust** to corpus variation. A default on the edge gives away metric AND is fragile. Sweep to find the
plateau and sit in its centre, not at the first value "that works".

**14c. Re-sweep at the end, not only while building.** Each knob's optimum **moves** when the others change
(interaction): the 22 August values were fixed with partial joint sweeps, but a clean one-factor-at-a-time pass
with the whole stack assembled found 3 more points of p@1/p@3. Cost: minutes. Do a final OFAT pass over the
complete configuration before freezing defaults.

---

## E. Build time versus runtime, and corpus identity

**15. Spend intelligence at build time; answer from structure at runtime.** But a **runtime pattern classifier**
can capture the same signal (authority, satellite) **without an expensive rebuild** — use it to MEASURE the gain
first; bake it into the build (closed, reviewed field) once confirmed. (It is deterministic — a pattern over slug
and type, no model — so it does not break Rule 2 of the general manual, which says so explicitly as of v1.2;
what gets baked into the build is the *result*, so it is not recomputed.)

**16. Corpus identity defects put a ceiling on ranking.** One instrument (the Terminal Use Agreement) was
chopped into `…page-NN` pseudo-documents, each competing as an independent document and flooding the top. "One
document = one node": fix identity in the build (Rule 14 of the router `02`; identity: Rules 15–16 of the general
manual). No ranking adjustment fully compensates for a corpus with broken identity.

**17. Isolate the signals that depend on infrastructure.** The dense layer (embeddings) lived behind a gateway
with its own authentication (401 locally). Design it **opt-in and separately measurable**, so the deterministic
wins (authority, routing, ranking) are not blocked waiting for infrastructure. Measure the hybrid when the
gateway is available.

---

## F. Checklist for the next graph knowledge base

1. Collect 20–30 real questions; answer 5 by hand, noting which documents you opened **and which ones the question gave no reason to open**.
2. Classify the failures into the 3 buckets. Do you really need graph traversal, or is it ranking and authority?
3. Name the pattern (inject facts, or route to documents?) and write the metric (ids, with decoys).
4. Model authority per document (core / supporting / peripheral) and the **principal↔satellite** relation BEFORE any sophisticated fusion.
5. Vocabulary and types = a **closed** classifier; never rank on the LLM's free text.
6. Write the eval with decoys and a leakage metric; run it on ≥ 2 corpora; put it in CI.
7. Every lever = an environment variable, a default that is a no-op where it does not apply, reversible. An honest A/B for each.
8. Measure before discarding (multi-hop, PPR, dense): cheap to test, expensive to assume wrongly.
9. Fix corpus identity in the build; do not patch it in the ranking.
10. Keep the infrastructure-dependent layer (dense) opt-in with its own A/B; **confirm the infrastructure block
    empirically** (a direct probe: here `_embed` → 401) before declaring it blocked and deferring it.
11. Before freezing defaults: a **final OFAT re-sweep** with the whole stack assembled, and leave every default in the
    **centre of its plateau** (more robust, and often better than the first value that worked).
12. Before climbing a step (graph), exhaust the previous one: a semantic layer with **question distillation** at
    write time and a small modern embedder; measure the jump on the same set of 20 questions (G.19–20).
13. **Measure before ADDING a component**, not only before discarding one: a reranker and query rewriting gave
    0 at small scale in the external material (G.20).
14. Require a **verbatim quote** as evidence for every LLM-extracted fact and re-verify it on every rebuild
    (G.25): faster review and staleness detected for free.
15. Hold back a third of the real questions as a **blind test** never used to sweep knobs (our own rule, not the
    source's; see G.29); it is the structural remedy for the overfitting of lesson 14.

---

## G. From the external material (2026-09-08)

> Read against these lessons: *Applying Knowledge Graphs* and *Do you even need a knowledge graph?* (Glitch Cat
> Club, August 2026), saved in `Material/`, and the `graph-memory-starter` repository (commit 496a6e9,
> 2026-08-30) read in full, plus *Your First Knowledge Graph* (same source, added 2026-09-08). Other people's
> figures are demonstrations, not benchmarks (Rule 67 of the general manual): reproduce on GNL and settlement
> before repeating them to anyone.

**18. Maturity ladder: folders + search → semantic layer → graph → ontology with owners.** Each step is climbed
only when the previous one **fails, measured**. It matches lesson 1 (the GNL failure was ranking, not graph).
External evidence: the frontier coding agents run without an index (agentic search over files), and in an
independent 2025 benchmark keyword search (41.5) beat four memory or graph systems (21–28). A client who asks
for "a graph" usually needs step 1 done well.

**19. Distil each chunk into the questions it answers and index THOSE (Cerebras's idea).** It is the semantic
twin of the `question`-kind aliases (Rules 27–28 of the general manual): index in the shape you will search for.
Measured on a personal corpus (MRR, same 20 questions, 17 deliberately rephrased): naive 0.17 → cut on headings
0.30 (+76%) → index the questions 0.43 (+43%) → small modern embedder 0.52 (3.1× overall). **To try on GNL**:
generate 2–3 questions per chunk in the build (LLM, once, offline) and index them beside the chunk; measure
p@1/p@3 with and without. Cheap, and it attacks the vocabulary gap *inside* a document (intra-document bucket
2, lesson 26) without touching the graph. Note: for Spanish a small **multilingual** embedder is needed.

**20. Measure before adding, not only before discarding (the mirror of lesson 3).** In that same experiment the
**reranker** and **query rewriting** moved nothing at small scale and were cut; Cerebras does get value from a
reranker at 15,000 questions a day. A component that works at one scale is not inherited at another: every
component enters with its A/B or does not enter (consistent with lesson 10).

**21. The cost of the graph is not compute: it is governance.** "An LLM can do the extraction; it cannot own
what is true." In practice an ontology is data owners, a dictionary of terms, quality rules and named people who
decide disputes. For the client proposal: the graph is cheap to run and expensive to be right; budget the
authority ranking (lesson 4) and an owner per document family as explicit line items, not as assumptions.

**22. The economic argument for the client: fixed cost per question and a cheap model at runtime.** Measured on
the three-file trap case: without a graph, 660–1,180 tokens of reading and 5–13 calls, growing with the corpus,
and the small model got it wrong; with the injected graph, ~400 fixed tokens, 2 ms, 0 calls, and **every** model
size got it right. Correctness moves to the build (strong model, once); runtime can use a cheap model. It is the
quantified version of "spend intelligence at build time" (lesson 15).

**23. Ranking by membership of a path between seeds.** When a question seeds on 2+ entities, the edges that lie
**on a path between the seeds** are worth more than those hanging off a single one. A cheap cure for top-k
*crowding* by dense hubs, with no new data. Keep for when bucket 2 questions (real multi-hop) appear; today GNL
has none (lesson 6).

**24. Warning when copying `graph-memory-starter`.** The manual replaces two parts: (a) it stores conditions
(amounts, dates) in the entity *description* and lets the model apply them → as soon as two rules overlap, the
guard on the edge is needed (Part 9); (b) its recursive query walks both directions without distinction → exactly
the hub leak Rules 31–34 correct. The rest (three tables, hash-derived ids, injection hook, two jobs: seed and
walk) is the same design.

**25. "No quote, no entry": a mechanical gate for LLM extraction.** In the repository every distilled entry must
carry a **verbatim** quote from its source; the build re-reads the source and drops the entry if the quote is not
there word for word, and repeats this on every rebuild. Translated to the graph: an `evidence` column on
`relations` with the sentence the edge came from. Three things for free: extraction becomes partly mechanical
(the model chooses the predicate, it cannot invent the proof), the staleness report (Rule 74 of the general
manual) becomes a query (quote no longer present → fact flagged), and the reviewer sees the sentence beside the
edge. For OKF: the free-text `doc_type` with 150 values (lesson 9) would have shown up earlier if every label had
required evidence in the document.

**26. Distillation closes the hidden hop INSIDE a document, not BETWEEN documents.** In the repository's tests,
the out-of-office memo distilled into "who signs while Sarah is away?" answers on its own, with no graph; but
"an £800 refund in March, who signs?" stops at the £500 rule because the delegation lives in another file.
Practical rule for bucket 2: if the hop is inside the same document, distil (lesson 19); if it crosses
documents, graph (or the principal↔satellite relation if it is precedence, lesson 5).

**27. Start-up cost of an embedder inside a per-prompt hook.** Measured in the repository: ~0.9 s per prompt
loading the model in every process, < 0.1 s keyword-only, 2 ms for the graph. If the dense layer goes in the
hook, either keep the model warm in a separate process or fire it only when the graph or router does not seed.
It matches lesson 17: the dense layer isolated, opt-in and measured separately, in latency too.

**28. A write path that blocks nobody (the repository's `digest/`).** Filtered in code, not by a model (only the
user's words and the replies; tools, results and reasoning are dropped); a minimum-turns threshold ("below it,
the session is not memory"); deferred, background writing (staged to disk, or a separate headless process);
append-only log; a failure leaves the staged entry in place and records the reason for a retry; a content hash
so that re-distilling is idempotent; the child process runs in an empty folder without the parent's session
markers, so it neither fires hooks nor captures itself. A useful pattern if the client's chatbot must learn from
its own sessions without anyone waiting.

**29. Blind test: the structural remedy for lesson 14.** Split the real questions in two: a tuning set and a
**held-out** set the build never sees until a phase is declared done. Every answer from the held-out set must
cite the sentence that answers it; the score that comes out is the honest state of the system and the
specification of what to fix next, not a figure to publish. In OKF the sweeps of 22 and 24 August were done on
the same set that is reported (14, 14b); the next knowledge base starts with the held-out third from day one.

**30. The reject log is the build's miss log.** Everything the extraction proposes outside the closed lists (an
unknown predicate, an unknown type, a name the register cannot resolve) goes to a log with the chunk and the
sentence, never to the store. One line summarises the write path: *the AI proposes; the code decides what is
written*. A predicate rejected fifty times is a vocabulary gap; a name parked fifty times, a register gap. The
150 `doc_type` values of lesson 9 would have been 150 reject-log lines instead of an unusable column.

**31. Identity register before events.** Separate **master data** (people, roles, units, principal contracts)
from **event data** (amendments, minutes, notices, invoices): events resolve *against* the masters, never
against each other. The register (one golden record per real thing plus all its aliases) is built and reviewed
before events are ingested, because an error in it is inherited by everything below. It is lesson 16 ("one
document = one node") generalised: the model and the register set the quality ceiling. For spoken corpora
(transcripts), add a phonetic key to the duplicate detectors.

**32. Named queries before the walk.** Once the real questions exist, a few shapes recur ("which annexes and
amendments does contract X have?", "what was in force on day D?", "who is responsible for what?"). Each is
written as a parameterised query against the store: exact, complete and trivial to test. Route to the query when
the shape matches and leave the bounded walk for the rest. In a document router, the query "principal plus its
in-force satellites" IS the typed routing of lesson 5.

**33. Ground the definitions in a standard, without copying the list.** Rule 1 of the general manual forbids
adopting someone else's vocabulary; it does not forbid anchoring your own. Every type derived from the corpus
carries a written definition and an origin (schema.org, iCalendar, or "home-grown, because…"), and that
definition travels in **every** extraction call so that `person` means the same thing on page 1 and on page 900.
Without a written definition, every read invents its own: it is the YAML front-matter drift of the "second
brains" nobody governs. And when a relation needs more attributes than guard, validity and provenance (a
decision with a decider, a date and a successor), it becomes a node (the W3C n-ary pattern).

---

## H. What the v1.2 cross-review of the manual changed (2026-09-08)

> Six reviews in parallel over `00` and its project manuals: internal coherence, alignment with the sources,
> code execution, cross-document consistency, fitness as input for Claude Code, and verification of external
> citations. What affects these lessons:

**34. Reference code also lies if the test looks at the wrong set.** The manual's kernel (Part 19) returned the
hub-leak edge in the result while its self-test, which only looked at the set of "contributing" nodes, passed.
Exactly the "looks fixed and is not" of its Rule 32. Fixed and tested on the returned edges. Corollary for OKF:
every eval asserts on what the consumer *sees* (the plan's ids), not on an intermediate set.

**35. The router's flagship example passed for the wrong reason.** The delegations document (D04) was selected
because it "defines" the holder, two hops away, and not because of the August substitution: the same plan came
out for March, for September and with no date. Fix: three hops, D04 authoritative only for the *substitute*, and
an eval case that requires its **absence** outside the window. It is lesson 12 (decoys) applied to time: without
the absent case, the validity window was not being tested.

**36. The two arms of an A/B must be built from the same documents.** In the public demonstration the search
arm ran over 12 raw documents with decoys and the graph was extracted from 8 hand-modelled documents without
them; the figures mix "graph versus search" with "curated versus raw corpus". For the OKF A/B: same corpus, same
decoys, on both arms (lesson 13 extended).

**37. Fail-open and fail-closed no longer contradict each other in the manual.** An empty result is not a
failure (it is rendered as an explicit *miss*); authority questions routed to the graph fail closed as a scoped
exception to "never block the model's search"; and the miss log is the only exception to "do not log the prompt
text". Lessons 10, 13, 14b and 14c are now Rules 76–78 of the general manual (§14.4).
