# Rule retrieval evaluation

Run on 2026-12-28 against 167 cards (`cards_sha256` `24866cde023ba3c5…` in `build/cards.json`), retriever defaults in
`engine/src/Dm.Core/Knowledge/RuleRetriever.cs`. Reproduce with:

```sh
. tools/env.sh
dotnet test engine/Dm.sln --filter "FullyQualifiedName~RetrievalEval" --logger "console;verbosity=detailed"                     # dev
DM_EVAL_HELDOUT=1 dotnet test engine/Dm.sln --filter "FullyQualifiedName~RetrievalEval" --logger "console;verbosity=detailed"   # dev + heldout
```

## What is measured

- **Questions**: `evals/rules-questions-research.json`, 30 community-sourced rules questions (20 dev, 10 heldout, split
  fixed by that file). They are **not expert questions**.
- **Gold**: `knowledge/rules/eval/retrieval-gold.json`, **builder-authored**: for each question, the card ids whose text
  supports the reference answer, plus the intents and scene tags a correct interpreter would plausibly supply. Not
  expert-reviewed.
- **Query text**: the question plus its `context` field. The reference answers are never given to the retriever.
- **Recall@budget**: gold cards present in the selection, after trimming to the token budget (tokens estimated as
  characters / 4). "All gold" counts questions where every gold card was returned.
- Two modes: **intents + text** (builder-assigned intents and scene tags, as the game would call it after the
  interpreter has classified the input) and **text only** (`ask_rule`, no routing: BM25 alone).

## Results

| Split | Mode | Budget | Recall | All gold | Mean tokens sent |
|---|---|---|---|---|---|
| dev (20) | intents + text | 1600 | 32/33 (97.0%) | 18/19 | 1206 |
| dev (20) | text only | 1600 | 27/33 (81.8%) | 13/19 | 839 |
| dev (20) | intents + text | 800 | 23/33 (69.7%) | 10/19 | 711 |
| dev (20) | text only | 800 | 25/33 (75.8%) | 11/19 | 678 |
| **heldout (10)** | intents + text | 1600 | 20/20 (100%) | 10/10 | 1017 |
| **heldout (10)** | text only | 1600 | 18/20 (90.0%) | 8/10 | 706 |
| **heldout (10)** | intents + text | 800 | 18/20 (90.0%) | 8/10 | 702 |
| **heldout (10)** | text only | 800 | 18/20 (90.0%) | 8/10 | 667 |

One dev question (rq-024, Sneak Attack once per turn) has no card: class features are not carded. It is scored on
section search instead: the gold section `srd521:sec.classes.rogue` is in the top 5 of `RuleLibrary.Search` (1/1).
No heldout question needed a section.

## How the splits were used

- The retriever (stemming, title/alias bonus, the "query names this card" rule, thresholds, order of routing / text /
  requires) was tuned on the **dev** split only, over six runs. First dev run: 81.8% (intents + text) and 69.7%
  (text only) at 1600.
- Four card edits and three research-provisional rulings were made after reading dev reference answers (Hide wording,
  Darkvision and magical Darkness, unseen area-of-effect origin, sight not required for targeting; rulings rp-0001 to
  rp-0003). These change card content, not which card is retrieved, but they mean dev is not a clean measure of
  answer quality.
- The **heldout** questions were first read after the retriever was frozen, in order to write their gold card ids.
  The heldout run above is the only one made; nothing was changed afterwards.

## Read these numbers with care

- Ten heldout questions is a small sample; one miss moves recall by 5 points. Heldout scoring above dev is noise or
  easier questions, not evidence of generalisation.
- The gold, the intents and the scene tags were all assigned by the same builder who wrote the cards and the routing
  table. An independent labeller would disagree on some. "Intents + text" assumes a perfect interpreter.
- Recall says the right card was sent. It does not say the card is correct, or that a model answers correctly from it.
  No model was called in this evaluation.
- The questions are rules-lawyer questions in English. The game's main use, free-form player actions (often in
  Spanish), is covered only by unit tests (`RuleRetrieverTests`), not by a scored evaluation.
- Known misses. Dev, intents + text: rq-001 lacks `core.passive-perception` (the question never mentions perception).
  At an 800-token budget the routed cards for `cast_spell` and `hide` fill most of the budget and push text matches out.
  Text only: questions that need two cards often get one (rq-003, rq-006, rq-008, rq-022, rq-027; heldout rq-002, rq-009).
