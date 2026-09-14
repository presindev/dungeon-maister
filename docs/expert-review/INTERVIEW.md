# Dungeon mAIster — D&D expert interview

Thank you for helping us design Dungeon mAIster: a visual single-player game with an LLM Dungeon Master, a player-controlled protagonist, and companions with their own personalities and relationships. The player talks freely to NPCs and the DM; there are no predefined dialogue choices. A deterministic engine resolves dice, resources, movement, and consequences.

Our priorities are **player freedom and an adventure that feels unique**. We want the DM to use D&D as a coherent foundation while making fair, consistent rulings for unexpected ideas. We start with medieval adventures of roughly 3–4 hours, then support multi-session stories and a persistent world with successive adventures and continuing parties.

We are proposing [SRD 5.2.1](https://www.dndbeyond.com/srd) as the initial mechanical corpus, plus a separate curated DM-advice library. We have downloaded the SRD, but have not populated or approved a rules knowledge graph. Your answers will shape source selection, rule coverage, the proposed ontology, and evaluation cases. You do not need to understand graph databases or AI engineering.

Please answer in English or Spanish. Short answers, links, and bullet points are welcome. Mark uncertainty and distinguish published rules, your interpretation, and house rules. Do not send unauthorized book copies; titles, editions, sections, and page references are enough.

## A. Background and review scope

1. What name should we use in review records? Which D&D editions have you played/run, and how familiar are you with the revised rules represented by SRD 5.2.1?
2. What kinds of games do you run: tactical combat, character drama, exploration, mysteries, open worlds, long campaigns? Which areas would you prefer another expert to review?
3. Would you be willing to review a small rules/ontology proposal after this interview, then try a playable build later? What review format and approximate time commitment would work for you?

## B. Rules sources and first playable coverage

4. Is SRD 5.2.1 a sensible foundation for this game? Which important experiences would its scope exclude? Please separate missing content from missing general mechanics.
5. Which additional official or third-party sources would materially improve it? For each, give a link/title, edition, purpose, and any compatibility concerns. Please distinguish rules, official corrections, explanatory commentary, DM craft, and inspiration.
6. How should we resolve disagreements between sources? Which corrections or clarifications apply to the selected version? Which commonly cited sources should not be treated as authoritative?
7. For a level 1–3 first playable version, which classes, features, spells, creatures, and exploration/social mechanics form a satisfying manageable set? Which dependencies must accompany each recommended option? Which apparently simple features conceal difficult interactions?
8. What bookkeeping should be automated faithfully, and which optional simplifications would meaningfully change the experience? We intend to label such choices rather than silently alter rules.
9. What are the most common mistakes you would specifically check in a videogame adaptation of this rules version?

## C. Your real rules questions — essential for the knowledge graph

Please provide **15–30 questions you have actually encountered**, in your own words, including incomplete or informal wording. Real questions help us test whether the knowledge system understands the way people ask things. If you cannot provide that many now, send what you have and mark the remainder pending; we will not invent replacements and describe them as your questions.

For each question, use this template:

```text
Question ID:
Question, as originally asked or faithfully remembered:
Situation/context needed to answer:
Edition/version:
Where it arose (your game, player question, discussion, etc.):
Expected answer, or acceptable range of rulings:
Authoritative source(s), section/page if known:
Other rules that must be considered together:
Tempting but wrong answer/source/version, if any:
Uncertainty or disagreement:
```

It is fine to leave an answer or citation unknown. We will research it and return an evidence card for your review. Please include different situations from your actual experience, rather than rephrasing one example many times.

We will split the set before tuning: approximately two thirds for development, one third held out. Expected answers and required/forbidden evidence IDs remain evaluation references, not material fed to the DM for answering those cases. If we use a held-out failure to improve the system, it becomes a regression case and we need new held-out questions for a fresh blind evaluation.

## D. Freedom, improvisation, and fair rulings

10. Describe two or three real occasions when a player proposed something unexpected. What did they intend, how did you rule, and what made the ruling satisfying or unsatisfying?
11. How do you choose between automatic success, a roll, success with a cost, and impossibility? What should the player know about risks before committing?
12. When would you deliberately go beyond the book or make an exception? What limits preserve trust, fairness, and consistency? Which rules should remain stable even when an exception would produce a dramatic moment?
13. How would you record and reuse a precedent without turning a one-off ruling into an exploitable permanent ability? When do changed circumstances justify a different result?
14. How do you explain that an action cannot work without shutting down creativity? What would make an explanation feel like a fabricated obstacle or railroading?
15. How should the DM handle a compound declaration whose later steps depend on new information? When should it interrupt, clarify, or let play flow?

The following are **product-design probes, not substitutes for your real questions in section C**. They come from the intended interaction style. Please discuss what information you would need and reasonable ways to adjudicate; there need not be one answer.

- A player says, “I start screaming like a crazy man.”
- A player says, “I start digging.”
- A player proposes a physically plausible stunt that is not a named action in the book.
- A player tries to keep talking while enemies are acting or while a danger is unfolding.

## E. Companions, relationships, and continuity

16. What makes a companion feel independent without stealing the protagonist's agency? When is refusing an order appropriate, and how should that be communicated before consequences occur?
17. How should morals, affiliations, witnessed acts, rumors, and conversations affect friendship, trust, resentment, love, or indifference? What stops the system from becoming a simple approval-point game?
18. Which relationship developments require gradual buildup? How should apologies, deception, conflicting loyalties, and discovering a past act work?
19. After the protagonist dies, the player may end the game, take over a surviving companion, or introduce a new character. What should carry over, what should not, and how would you make the transition plausible without weakening death's consequences?
20. What facts must survive months of play? How do you track unresolved promises, factions, secrets, and old NPCs? What should persist when one adventure ends and another begins with the same party?

## F. DM practices, voice, and player experience

21. Which DM practices, community guidelines, authors, or resources do you trust? Provide links where possible and say what each contributes. What popular advice would you avoid for this particular game?
22. How would you assess a warm, intelligent, articulate, imaginative, funny DM without rewarding verbosity or constant jokes? How should its voice adapt to dark or serious moments?
23. How do you balance proactive events and conversations against interrupting the player too often? What should always interrupt play immediately?
24. What makes an adventure feel genuinely shaped by player decisions rather than a fixed plot with renamed characters? What evidence would convince you that this game offers real freedom?

## G. Reviewing the results

After source research and a draft vocabulary, we will send a small packet containing source excerpts/anchors, proposed facts and dependencies, uncertainties, and representative questions. You can approve, correct, reject, or request discussion. Please do not approve content outside your expertise by default.

Later, we will review three layers separately:

| Layer | What we ask you to judge |
| --- | --- |
| Knowledge retrieval | Did we find all relevant rules and exclude misleading versions or irrelevant material? |
| Mechanical execution | Were the rules/ruling applied correctly to the situation, with correct resources and consequences? |
| DM behavior | Did it understand the player, support meaningful creativity, preserve agency, and maintain believable continuity? |

25. Are these proposed behavior dimensions appropriate: creative freedom, meaningful uniqueness, fairness, agency, clarity, continuity, companion credibility, and pacing/personality? What would you add or change?
26. For each dimension, what distinguishes unacceptable, adequate, and excellent behavior? We propose a 1–5 scale: 1 = defeats the intended experience, 3 = functional with notable problems, 5 = consistently convincing in the reviewed case; 2 and 4 are intermediate. Please give concrete anchors from your experience.
27. What failures should block release even if other scores are good? We propose unresolved major rules errors, lost/duplicated irreversible state, secret leakage, forced player decisions, and contradictory campaign history as blockers for the affected scope.
28. Could you review a short mixed session featuring exploration, free-form NPC interaction, a creative action, combat/retreat, and a delayed consequence? Later, could you review a continuation with the same party?

## What happens next

1. We summarize your answers and return unresolved questions with evidence.
2. We draft the source-authority policy and vocabulary proposal from the corpus and your real questions.
3. You review definitions, dependencies, scope, and ambiguities before we populate the graph. We record approved artifact versions and reviewer decisions.
4. We extract and review a small slice, measure retrieval against a simpler baseline, then expand approved coverage.
5. We test executable mechanics and contextual rulings separately, then run the playable review. Your judgments guide the model-quality/cost experiment; we will not choose a cheap DM that fails the agreed quality floor.

Please send completed answers back to the project owner. Nothing here assumes you have already agreed to ongoing review, and no graph fact or evaluation result will be labeled expert-approved before you actually review it.
