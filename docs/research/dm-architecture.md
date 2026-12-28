# DM architecture: research and recommendation

**Date:** 2026-12-28 · **Status:** agent research and proposal, not an owner decision and not an implemented design.
**Scope:** how the LLM Dungeon Master should be organised so that every campaign is different, the story is improvised, and it stays coherent and rules-true over hours and sessions.

This document extends [PLAN.md](../../PLAN.md) §7 (decision loop), §9 (generation), §11 (memory) and §14 (DM modules) with evidence from shipped products and research, and with concrete schemas. Where it disagrees with PLAN.md it says so. It does not change any knowledge-review gate: the SRD rulepack is still unapproved, and everything below treats rule knowledge as "whatever the engine and the enabled, reviewed corpus provide".

**Source confidence.** Each citation carries a tag: **[V]** the page was fetched and read in this session; **[S]** taken from a search-result summary of the page, not read in full; **[M]** from the author's prior knowledge, not re-verified today. Treat [S] and [M] claims as leads to check before quoting them elsewhere.

---

## 0. The recommendation in one page

1. **The engine owns truth; the model owns meaning.** Canon is the set of committed events and facts in SQLite. Prose is never canon. The model reads a context packet built by the engine and returns typed proposals; the engine validates, rolls, commits.
2. **Variety comes from the engine's dice, not from the model's imagination.** Before any model call, the engine draws a seeded "oracle hand" (theme, antagonist, twist, location set, faction conflict, tone, spark words) and assigns all proper names. The model's job is to make that specific hand make sense.
3. **The adventure is a situation, not a plot:** an *adventure bible* with truths, factions with clocks, 6–10 NPCs (want / method / secret / voice / knowledge), a location node graph, a floating secrets-and-clues list, and ending *predicates*.
4. **One Claude call per ordinary turn**, returning a structured `TurnPlan` in which uncertain actions carry **pre-committed stakes and pre-written success/failure narration**. The engine rolls and displays the matching branch. The dice animation hides no latency because there is no second call. A second (narration) call is used only for multi-roll sequences.
5. **Memory is a bi-temporal fact store plus entity cards plus trackers** (threads, promises, secrets, clocks), with hierarchical summaries as navigation aids only. Retrieval is deterministic first (who is here, what was mentioned, what is linked), embedding recall second.
6. **Every NPC has a knowledge set.** NPC dialogue is generated from that NPC's view only. Minor NPCs run on the local model with only their own view in context, so they cannot leak what they were never given.
7. **A deterministic drama manager** (tension phase, clocks, chaos factor, interrupt budget) tells the DM *what kind of beat is due*, never what the dice say.
8. **Evaluation is a headless harness**: planted-fact probes, dead-NPC, inventory, secret-leak and rule-compliance tests, an LLM player with several personas, and a variety metric across seeds.

---

## 1. What fails in existing AI DMs, and why

| Failure | What it looks like | Root cause | Evidence |
| --- | --- | --- | --- |
| **Forgetting** | A name, promise or item from an hour ago is gone | History falls out of context; what replaces it is a lossy summary plus top-k similar chunks keyed on the *last action* | AI Dungeon summarises "older parts of your story as they drop out of the context", creates a memory every six actions, ranks memories by embedding similarity to the most recent action, and evicts least-used memories when the bank is full; it warns that edits far back "may not" reach the summary ([help.voyage.io](https://help.voyage.io/faq/the-memory-system) [V]). Lorebook systems only fire on keyword match within a search window ([NovelAI](https://docs.novelai.net/en/text/lorebook) [S], [SillyTavern](https://docs.sillytavern.app/usage/core-concepts/worldinfo/) [S]). |
| **Contradiction** | A character is in a car, then on a road, then in the car | No world state exists apart from the text. "The only reality to the game is what you read" | Ian Bicking's design review of Hidden Door ([ianbicking.org](https://ianbicking.org/blog/2025/08/hidden-door-design-review-llm-driven-game) [V]). RPGBench: models write engaging stories but "struggle to implement consistent, verifiable game mechanics, particularly in long or complex scenarios" ([arXiv 2502.00595](https://arxiv.org/abs/2502.00595) [V]). A 2022 fine-tuned model reached only 58% joint accuracy tracking D&D state ([arXiv 2210.07109](https://arxiv.org/pdf/2210.07109) [S]). |
| **State updated by a second guess** | Inventory or position silently wrong | State is edited by an LLM *after* narration, reading the prose and inferring changes | Friends & Fables: after narration, "separate LLMs review the game state, your message, and Franz's response, then apply changes"; outcomes are "probabilistic" and "will likely never be 100% perfect" ([fables.gg](https://fables.gg/blog/how-franz-works) [V]). |
| **Yes-man drift** | Every plan works; the player can talk the DM into anything | Chat models are trained toward agreement; adjudication is done by the same pass that is trying to please | Hidden Door review: "the player almost always succeeds", choices are trivial ([ianbicking.org](https://ianbicking.org/blog/2025/08/hidden-door-design-review-llm-driven-game) [V]). CoC-Seduce benchmarked 22 LLM adjudicators against 5,376 adversarial samples: players bypass adjudication by "rhetorical injection"; "neither newer releases nor explicit reasoning reliably confer adjudication robustness"; pseudo-logic framing works best ([arXiv 2607.02802](https://arxiv.org/abs/2607.02802) [V]). CriticaLLM adds a separate judge and tests 11 manipulation attack types ([arXiv 2610.21525](https://arxiv.org/abs/2610.21525) [V, abstract]). |
| **No stakes** | Failure changes the wording, not the world | Outcomes are decided while writing prose, so the model takes the smooth path | Bicking's prescription: "Commit to outcomes before prose" and "Allow consequential failure" ([same review](https://ianbicking.org/blog/2025/08/hidden-door-design-review-llm-driven-game) [V]). |
| **Rules hallucination** | Invented modifiers, wrong action economy, made-up spells | The model is asked to *be* the rules | "Setting the DC" (NeurIPS 2025) had to put a rules engine around the models as "a guardrail to minimize hallucinations" ([UCSD](https://today.ucsd.edu/story/from-chatbots-to-dice-rolls-researchers-use-dd-to-test-ais-long-term-decision-making-abilities) [V]). FIREBALL: narration grounded in true game state is measurably better ([arXiv 2305.01528](https://arxiv.org/abs/2305.01528) [S]). CALYPSO: LLMs work better as DM *assistants* than as replacements ([arXiv 2308.07540](https://arxiv.org/abs/2308.07540) [S]). |
| **Sameness across runs** | Elara, Elias, a lighthouse, a clockmaker, the Whispering Woods | Post-training pulls open-ended fiction to a small mode; a new seed does not move it | "Elias in the Lighthouse, Again?": 20,000 stories, four models, five prompts; eleven words appear in 88.3% of stories; "Elias" in 26.5%, "Mara" 16.7%, "Elara" 13.1%; little difference between models ([arXiv 2605.26492](https://arxiv.org/abs/2605.26492) [V, abstract]; [Cornell](https://news.cornell.edu/stories/2026/10/who-elias-lighthouse-keeper-ai-fiction-tells-same-old-story) [S]). LLM outputs are more similar to each other than human outputs are ([arXiv 2501.19361](https://arxiv.org/abs/2501.19361) [S]). |
| **Context overload** | The DM follows instructions worse as the campaign grows | Everything potentially relevant is stuffed in | Franz 2.0 moved to a small, typed, budgeted "Working Context" because "less is more", and replaced fluffy memory summaries with a concise plot + plan updated every message ([fables.gg patch notes](https://fables.gg/patch-notes/franz-20-working-context-lore-improved-planning-and-more) [V]). |

**Where the field has converged.** Latitude's Voyage (April 2026) separates a deterministic World Engine from narration: "The World Engine simulates the world and keeps track of what happens, and then the AI turns that into the story" ([TechCrunch](https://techcrunch.com/2026/04/21/voyage-is-an-ai-rpg-platform-for-creating-custom-gaming-worlds-with-ai-generated-npc-interactions) [S]). Hidden Door frames the LLM's job as "a translation problem, not a generation problem" ([PC Gamer](https://www.pcgamer.com/hidden-door-ai-game-narrative-rpg) [S]). Infinite Craft keeps its world consistent by caching the first answer for each pair forever ([Wikipedia](https://en.wikipedia.org/wiki/Infinite_Craft) [S]) — a tiny example of "generate once, then it is canon". Suck Up! bounds the model with a small engine-side trust system instead of restricting the model's language ([itch.io devlog](https://itch.io/devlog/649717/postmortem) [S]). 1001 Nights turns LLM text into game objects only through keyword extraction that the game controls ([arXiv 2308.12915](https://arxiv.org/abs/2308.12915) [S]). Inworld restricts each character to knowledge that exists in its world ("Fourth Wall") and separates shared from per-character knowledge ([inworld.ai](https://inworld.ai/blog/what-is-a-character-engine-a-game-engine-for-ai-npcs) [S]).

This project already has the hard half (a deterministic, event-sourced engine with idempotent commands). The remaining design problem is the interface between that engine and the model. The rest of this document is that interface.

**Lessons from non-LLM storytellers** worth keeping:

- *Wildermyth* alternates hand-authored structure with procedural events selected by character traits and history; only "the days that matter" get text ([GDC 2022](https://gdcvault.com/play/1027614/Independent-Games-Summit-Session-Getting) [S]). → Select beats by entity tags and history, not at random.
- *RimWorld* storytellers pace threats on on/off cycles scaled by wealth and recent losses ([RimWorld wiki](https://rimworldwiki.com/wiki/AI_Storytellers) [S]). → A director that reads state and schedules pressure.
- *Left 4 Dead*'s AI Director tracks per-survivor intensity and cycles Build Up → Sustain Peak → Peak Fade → Relax, withholding threats during Relax ([Booth, Valve 2009](https://cdn.fastly.steamstatic.com/apps/valve/2009/ai_systems_of_l4d_mike_booth.pdf) [M for the phase names; the deck was not re-read]). → §5.
- *Dwarf Fortress* stories emerge from simulated entities with needs, memories and relationships [M]. → Factions and NPCs act off-screen through clocks, so the world moves without the model.
- *Baldur's Gate 3* gets reactivity by flagging a very large number of authored world facts and checking them in dialogue [M]. → Flags are facts; the model is our substitute for the authored branches, but the flag store is the same idea.
- *Façade* sequences "beats" with a drama manager, each annotated with its effect on tension ([Mateas & Stern, GDC 2003](https://faculty.cc.gatech.edu/~isbell/classes/reading/papers/MateasSternGDC03.pdf) [S]); experience management generalises this ([Riedl & Bulitko](https://cs.uky.edu/~sgware/reading/papers/riedl2013interactive.pdf) [S]).

---

## 2. Campaign generation that guarantees variety

### 2.1 Principle: the engine draws, the model justifies

Asking a model for "a unique adventure" returns its mode. Asking it to reconcile *a drowned monastery, a debt-collector antagonist who believes she is saving the town, a famine, and the twist "the patron is the victim"* forces it off the mode, because the combination was not chosen by the model. Tabletop solo play has used this for decades: Mythic GME gives the oracle a chaos factor, an event focus table and two-word meaning tables, and the player interprets ([Word Mill Games](https://www.wordmillgames.com/) [M]; mechanics summarised from secondary sources [S]).

The generation RNG is a separate seeded stream from the mechanics RNG (an invariant of the retired prototype, see [ARCHITECTURE-prototype.md](../archive/2026-09/ARCHITECTURE-prototype.md), worth keeping in the C# engine). The draw is stored with the campaign, so a campaign can be regenerated or audited.

### 2.2 The oracle hand

Tables are original content authored for this game (they are small: 20–60 rows each). Draw without replacement against the local history of previous campaigns so recent rows are down-weighted.

```json
{
  "oracleHandId": "oh_7f3a",
  "generationSeed": 2893417713,
  "tone": ["wry", "melancholy"],
  "theme": "debt and what is owed to the dead",
  "antagonist": { "archetype": "creditor", "motive": "sincerely believes she is saving them", "method": "contracts and patience", "scale": "one valley" },
  "twist": "the patron who hires the party is the injured party, not the villain's victim",
  "locationSet": ["drowned_monastery", "toll_bridge_town", "salt_marsh", "charcoal_camp", "barrow_field"],
  "factionConflict": { "template": "two_claimants_one_resource", "resource": "the only dry road" },
  "macguffin": { "kind": "ledger", "property": "names the living as well as the dead" },
  "openingSituation": "a funeral interrupted",
  "constraints": ["no chosen-one prophecy", "antagonist never lies outright", "at least one faction is led by a commoner"],
  "sparkWords": [["abandon", "inheritance"], ["protect", "rumour"], ["delay", "harvest"]],
  "partyHooks": ["one PC owes money in this valley"],
  "cultures": ["marsh_folk", "river_guild"],
  "bannedTokens": "banlist_v3"
}
```

Rules for the tables:

- **Location rows are limited to what the 3D client can build** from the available kits. The location set is the join point between narrative variety and art; a row exists only when a scene template for it exists.
- **Antagonist is archetype × motive × method × scale**, four independent draws. Four tables of 12 rows give 20,736 antagonists before the model writes a word.
- **Twist and constraint rows are structural**, not flavour ("the ally and the antagonist want the same thing", "the dungeon is inhabited by non-hostile squatters").
- **Constraints include negative ones** drawn from a list of the model's measured habits (see 2.5).

### 2.3 Generation pipeline

Run once per campaign behind a "forging the adventure" screen. Latency does not matter here, so use the strongest model at higher effort; each pass is one structured call followed by engine validation and at most two repairs.

1. **Pitch.** Give the hand; ask for three one-paragraph premises that use *every* drawn element. The engine scores each for constraint coverage (deterministic keyword/slot check) and distance from stored premises of earlier campaigns (embedding), and picks one. The pitch uses role placeholders (`{ANTAGONIST}`, `{TOWN_1}`), not names.
2. **Skeleton.** Truths, factions with goals and clocks, NPC roles with want/method/secret. Still placeholders.
3. **Naming (engine).** The engine fills every placeholder from per-culture name generators and records the mapping. The model never invents a proper noun at generation time.
4. **Node graph and clues.** Locations as nodes with entrances, clue edges and encounter slots. The engine validates the graph (2.4) and materialises maps.
5. **Secrets, clue pool, ending predicates.** Then a final consistency pass: a model critic lists contradictions between truths, NPC secrets and faction goals; the engine checks referential integrity.

### 2.4 The adventure bible

One JSON document, versioned, stored in the campaign database. Most of it is DM-only. The player-visible projection is computed server-side.

```json
{
  "bibleVersion": 1,
  "campaignId": "c_01", "worldId": "w_01", "adventureId": "adv_01",
  "oracleHandId": "oh_7f3a",
  "premise": "A funeral in Saltreach is interrupted by a bailiff claiming the corpse as collateral.",
  "tone": ["wry", "melancholy"],
  "truths": [
    { "id": "T1", "text": "The Ledger of Vael binds debts across death; a debt recorded in it can be collected from heirs.", "visibility": "dm" },
    { "id": "T2", "text": "The monastery flooded eleven years ago when the Guild cut the upstream dike.", "visibility": "dm" },
    { "id": "T3", "text": "Nobody in Saltreach has been buried in consecrated ground for three years.", "visibility": "public" }
  ],
  "factions": [
    {
      "id": "F_guild", "name": "River Guild", "culture": "river_guild",
      "goal": "own the dry road before the spring tolls",
      "method": "buying debts", "resources": ["bailiffs", "the toll bridge"],
      "attitudeToParty": 0,
      "clock": { "id": "CL_guild_road", "label": "The Guild forecloses on the road", "segments": 6, "filled": 1,
        "portents": ["Bailiffs post notices on every door", "The ferryman is evicted", "Toll doubles; marsh folk are turned back",
                     "A marsh elder is jailed", "The Guild hires blades", "Saltreach belongs to the Guild"],
        "tickOn": ["day_passes", "party_fails_vs_guild", "party_ignores_notice"] }
    }
  ],
  "npcs": [
    {
      "id": "N_ostrava", "name": "Ostrava Kell", "role": "antagonist", "factionId": "F_guild",
      "want": "clear every debt in the valley, including the dead's",
      "method": "never lies; offers terms that are fair on paper",
      "secret": "S3",
      "fear": "that the ledger already lists her own name",
      "voice": { "register": "precise, courteous", "tics": ["counts things aloud"], "neverSays": ["trust me"], "sample": "Three sons, two fields, one unpaid winter. I am sorry for all six." },
      "knows": ["T1", "T2", "S1", "S3"],
      "statBlockRef": "srd:noble",
      "homeNode": "L_tollhouse",
      "status": "alive"
    }
  ],
  "locations": [
    {
      "id": "L_monastery", "name": "Vael Drowned Cloister", "template": "drowned_monastery",
      "entrances": [ { "from": "L_marsh", "kind": "causeway_low_tide" }, { "from": "L_barrow", "kind": "collapsed_crypt_tunnel" }, { "from": "L_town", "kind": "boat" } ],
      "clueSlots": 3, "encounterSlots": ["hazard:flooding", "social:squatters", "combat:optional"],
      "holds": ["the ledger (initially)"]
    }
  ],
  "edges": [ { "from": "L_town", "to": "L_tollhouse" }, { "from": "L_town", "to": "L_marsh" }, { "from": "L_marsh", "to": "L_monastery" } ],
  "secrets": [
    { "id": "S1", "text": "The patron, Brother Hale, signed the first Guild loan himself.", "pointsTo": ["N_hale"], "importance": 3, "status": "hidden" },
    { "id": "S2", "text": "The dike was cut on purpose.", "pointsTo": ["F_guild", "L_monastery"], "importance": 3, "status": "hidden" },
    { "id": "S3", "text": "Ostrava's own mother is listed in the ledger.", "pointsTo": ["N_ostrava"], "importance": 2, "status": "hidden" }
  ],
  "clues": [
    { "id": "K1", "reveals": "S2", "form": "tool marks on the dike stones", "anchors": ["L_marsh"], "floating": false },
    { "id": "K2", "reveals": "S2", "form": "a drunk mason's boast", "anchors": [], "floating": true },
    { "id": "K3", "reveals": "S2", "form": "a Guild work order", "anchors": ["L_tollhouse"], "floating": false }
  ],
  "endings": [
    { "id": "E_burn", "label": "The ledger is destroyed", "predicate": "fact(ledger.destroyed)", "aftermathSeeds": ["debts vanish; so do deeds"] },
    { "id": "E_guild", "label": "The Guild owns the road", "predicate": "clock(CL_guild_road).full", "aftermathSeeds": [] },
    { "id": "E_terms", "label": "A negotiated settlement", "predicate": "fact(settlement.signed)", "aftermathSeeds": [] }
  ],
  "contentBounds": { "levelRange": [1, 3], "statBlocks": ["srd:noble", "srd:guard", "srd:bandit"], "magicItems": [] }
}
```

How the tabletop craft maps onto this:

| Craft | Source | Data structure | Engine validator |
| --- | --- | --- | --- |
| Fronts, grim portents, impending doom | Dungeon World ([compendium](https://roll20.net/compendium/dw/Fronts) [S]) | `factions[].clock.portents`, last portent = doom | Portent count equals segments; doom maps to an ending predicate |
| Progress clocks (4/6/8 segments; a clock *reports* fiction, it does not drive it) | Blades in the Dark ([SRD](https://bladesinthedark.com/progress-clocks) [S]) | `clock` | Segments ∈ {4, 6, 8}; every clock has at least one `tickOn` the party can influence |
| Node-based design, three-clue rule and its inversion | The Alexandrian ([Three Clue Rule](https://thealexandrian.net/?p=7985), [node design](https://thealexandrian.net/creations/misc/node-design/node-design.html) [S]) | `locations`, `edges`, `clues` | Each importance-3 secret has ≥ 3 clues with ≥ 2 distinct anchors; each key node has ≥ 2 entrances; graph connected from the start node |
| Secrets and clues abstracted from location | Sly Flourish ([Secrets Serve You](https://slyflourish.com/secrets_serve_you.html), [Revealing Secrets](https://slyflourish.com/revealing_secrets.html) [S]) | `clues[].floating`; ≥ 1 floating clue per key secret | The DM may attach a floating clue to any scene; the engine marks it used |
| NPC = goal + method + secret | common GM practice [M] | `npcs[]` | Every NPC has all three; no two NPCs share a secret unless marked shared |
| Faction turn | Stars / Worlds Without Number ([summary](https://glyphngrok.substack.com/p/creating-factions-in-an-open-world) [S]) | Engine job at day boundaries (§5.3) | Dice by engine |
| 5-room dungeon (entrance/guardian, puzzle or roleplay, setback, climax, reward/revelation) | Johnn Four [M] | `encounterSlots` ordering template for a dungeon node | Optional template check |
| Chaos factor, random event focus | Mythic GME [M/S] | Runtime, §5.4 | Engine-rolled |

**Endings are predicates over facts and clocks, never scripted scenes.** The model proposes `end_adventure` only when a predicate holds or the player's actions have produced an ending the bible did not foresee, in which case it names the facts that justify it.

### 2.5 Anti-sameness tactics

1. **Names by the engine.** Per-culture generators (syllable tables or small Markov models built from original word lists), deterministic per campaign seed, with uniqueness per world. This includes names needed *during play*: when the DM introduces a new NPC it calls `spawn_entity` with a role and culture and receives the name back; it cannot type one.
2. **Ban-list, measured not guessed.** Seed it with the published offenders (Elias, Mara, Elara, lighthouse keeper, clockmaker, librarian — [arXiv 2605.26492](https://arxiv.org/abs/2605.26492) [V]) and the owner's examples ("Whispering Woods"). Then run the model 200 times on an unconstrained pitch prompt, count proper nouns and noun phrases, and ban the top-K. Re-measure when the model changes. The validator rejects any generated text containing a banned token.
3. **Negative examples from local history.** Feed the premises and antagonist tuples of this machine's earlier campaigns as "already used; do not resemble".
4. **Pick the least typical valid candidate.** Three pitches per hand; engine selects by distance from history, not by "best".
5. **Constraint cards that attack habits**: no prophecy, no amnesia, no ancient evil awakening, the antagonist is not a wizard, the tavern is not where it starts.
6. **Voice sheets**: every NPC carries `tics`, `neverSays` and one sample line; companions and minor NPCs are checked for n-gram overlap between each other at generation.
7. **Structural variety, not only skin**: the faction conflict template and the node-graph shape (hub, loop, chain-with-shortcut, two-poles) are drawn too.
8. **Variety is measured** (§6.3); a tactic that does not move the metric is removed.

---

## 3. The turn loop

### 3.1 Stages

```
player input (free text, or a UI verb)
  │
  0. FAST PATH (engine)          pure UI verbs: move, attack with equipped weapon, open inventory → engine command, no model
  │
  1. CONTEXT ASSEMBLY (engine)   scene facts, present entities, speaker, retrieved memory, director note, precedents  (§4.4)
  │
  2. PLAN CALL (Claude, 1 call)  → TurnPlan JSON: interpretation + ordered tool calls (+ narration branches)
  │
  3. VALIDATE (engine)           schema → references → grounding → legality → visibility → budget     ↺ ≤ 2 repairs
  │
  4. RESOLVE (engine)            roll dice, apply the chosen branch's effects, commit events atomically
  │
  5. PRESENT (client)            stakes line → dice → the matching pre-written narration; engine-rendered numbers
  │
  6. AFTERMATH (async, local)    soft-fact extraction, embeddings, critic, summaries, director update, companion bark
```

Everything in stage 4 goes through the existing command contract (campaign, branch, expected revision, request ID). The `TurnPlan` and the delivered text are persisted in the same transaction as the events, so replay never calls a model and an exact retry returns the stored result.

### 3.2 Intent: structured, but not a menu

The first section of the `TurnPlan` is the interpretation. It is not a classifier into fixed verbs; it separates *what kind of speech act* each part of the input is, because the invariants need that distinction ("a question is not an action; an offer is not a transfer").

```json
"interpretation": {
  "summary": "Kara bluffs the bailiff that the corpse carries marsh fever, hoping he backs off, while Jun quietly palms the writ.",
  "acts": [
    { "kind": "attempt", "actor": "pc_kara", "goal": "make the bailiff withdraw", "approach": "deception about disease", "targets": ["N_bailiff"], "uses": [] },
    { "kind": "attempt", "actor": "pc_jun", "goal": "steal the writ", "approach": "sleight of hand during the distraction", "targets": ["I_writ"], "uses": [] }
  ],
  "notActions": [],
  "assumptions": ["the writ is in the bailiff's belt pouch (scene fact SF12)"],
  "ambiguity": null
}
```

`kind` ∈ `attempt | say | ask_dm | ask_npc | offer | hypothetical | meta | ooc`. Only `attempt` and accepted `offer`s may produce state changes. `hypothetical` and `ask_dm` produce an answer and no effects. If `ambiguity` is set and matters, the plan contains one `ask_player` and nothing else.

### 3.3 Adjudication: needs a roll?

The model chooses among three outcomes, per PLAN §7: automatic success, impossible, or uncertain. For "uncertain" it must fill a `request_check` whose **both branches are written before the roll**:

```json
{
  "tool": "request_check",
  "id": "t2",
  "actor": "pc_kara",
  "check": { "ability": "CHA", "skill": "deception" },
  "dc": 15,
  "dcBasis": "bailiff is wary (attitude -1) but has no medical knowledge; precedent R_0007 used 15 for a comparable bluff",
  "advantage": { "state": "none", "sources": [] },
  "stakes": { "visibleToPlayer": "If he believes you he steps away from the bier. If not, he calls the guards.", "hidden": null },
  "onSuccess": {
    "effects": [ { "tool": "update_npc", "npc": "N_bailiff", "set": { "stance": "withdrawn" } },
                 { "tool": "assert_fact", "fact": { "subject": "N_bailiff", "predicate": "believes", "object": "the corpse is contagious", "kind": "belief" } } ],
    "narration": "The bailiff's hand stops an inch from the shroud. \"Fever,\" he repeats, and takes two careful steps back, counting them."
  },
  "onFailure": {
    "effects": [ { "tool": "tick_clock", "clock": "CL_guild_road", "by": 1, "reason": "party_fails_vs_guild" },
                 { "tool": "update_npc", "npc": "N_bailiff", "set": { "attitudeDelta": -1, "stance": "calling_guards" } } ],
    "narration": "He looks at the dead man's clean fingernails, then at you. \"I have buried fever,\" he says, and raises two fingers toward the bridge."
  }
}
```

Why this shape:

- **Stakes are committed before the dice**, so failure has a consequence the model already agreed to. This is the direct fix for yes-man drift and no-stakes play.
- **The model cannot soften a failure after seeing it**, because it never sees the roll in this call.
- **The engine can validate both branches** before either becomes real.
- **Sycophancy resistance**: the DC must come from the fixed ladder (5, 10, 15, 20, 25, 30) and cite a basis; the engine supplies comparable precedents and flags a DC more than one step from the nearest precedent for the same approach and target class. Persuasive rhetoric in the player's message is an *approach*, not an argument addressed to the adjudicator. The eval suite includes rhetorical-injection cases (§6).

The check is not shown as a confirmation dialog. The stakes line appears as DM speech, the dice roll, the result plays. (PLAN §7: "do not require a bureaucratic confirmation for each ruling".)

### 3.4 The tool set

"Tools" here are entries in the `calls` array of the `TurnPlan`, executed by the engine in order after validation. They are not a live agentic loop. Two read tools exist for a bounded second pass (see 3.6).

| # | Tool | Purpose | Engine validates before executing |
| --- | --- | --- | --- |
| 1 | `engine_action` | Invoke a rules action: attack, cast, dash, hide, use item, interact, rest | Action exists in the enabled rulepack; actor can take it now (action economy, range, line of sight, resources, conditions); targets exist and are visible to the actor |
| 2 | `request_check` | Ability check or saving throw with DC, stakes and both branches | Skill/ability exists; DC on ladder and within precedent tolerance; advantage sources are real scene facts or conditions; both branches pass validation as if executed; no branch is "nothing happens" |
| 3 | `request_contest` | Opposed check (grapple, hide vs. perception) | Both parties present; correct opposing skill per rulepack |
| 4 | `start_encounter` | Begin combat or a structured scene | Stat blocks ∈ `contentBounds`; count and placement fit the map; encounter budget for party level |
| 5 | `assert_fact` | Add a world fact, belief or rumour | Subject/object IDs resolve; does not contradict a canonical fact unless `supersedes` names it and the cause is a committed event; `kind` set; has no mechanical effect the engine does not implement |
| 6 | `update_npc` | Attitude, stance, location, status, goal | NPC exists and is alive (unless status change is caused by a committed event); attitude delta within ±2 per turn; location reachable in elapsed time |
| 7 | `npc_learns` | An NPC gains knowledge of a fact | A channel exists: present in scene, told by a knower, or a message event; recorded with source |
| 8 | `reveal_secret` | The party learns a secret through a clue | Secret is hidden; the clue is anchored here or floating and unused; marks clue used; writes party knowledge |
| 9 | `tick_clock` | Advance or reduce a clock | Clock exists; `reason` ∈ its `tickOn` or is a committed event; ≤ 2 segments per turn; portent text for the new segment is queued for delivery |
| 10 | `update_thread` | Open, advance or resolve a quest, thread or promise | IDs resolve; resolving requires a predicate or named facts; a promise names promiser, promisee and terms |
| 11 | `transfer_item` | Give, take, buy, sell, loot | Source actually holds the item/coins; receiver capacity; for purchases price within the rulepack's table tolerance; consent (an `offer` act accepted, or a successful check) |
| 12 | `spawn_entity` | Introduce a new NPC, item or sub-location | Role and culture given; **engine assigns name and ID**; stat block ∈ bounds; items are from the enabled list or are mundane; does not duplicate an existing entity (alias + embedding check) |
| 13 | `set_scene` | Scene transition, travel, time skip | Destination node exists and is reachable; travel time computed by engine; triggers scene-close jobs and the scene-start chaos roll |
| 14 | `advance_time` | Time passes within a scene | Duration bounded; triggers time-based clock ticks and condition expiry |
| 15 | `npc_speak` | A named NPC says something | Speaker present, alive, able to speak; text passes the knowledge-boundary check for that NPC (§4.5) |
| 16 | `interject` | A companion comments or objects | Companion present; cooldown and per-scene budget respected |
| 17 | `offer_ruling` | Contextual ruling beyond a direct rule (PLAN §7 contract) | Composed only of existing engine primitives; scope and duration bounded; recorded in the precedent ledger |
| 18 | `ask_player` | One clarifying question | Must be the only call; composer draft preserved |
| 19 | `end_adventure` | Propose an ending | A predicate holds, or named committed facts justify a new ending; open-thread report generated |
| 20 | `recall` (read) | Ask for more memory about an entity/topic | Query limited to IDs or a short phrase; results filtered by branch and by the caller's visibility |
| 21 | `lookup_rule` (read) | Ask for a specific rule passage | Returns only passages from the enabled, reviewed corpus; otherwise "not available — use a discretionary check" |

Top-level `TurnPlan`:

```json
{
  "schema": "turnplan/1",
  "campaignId": "c_01", "branchId": "b_main", "expectedRevision": 412, "requestId": "req_9c2e",
  "interpretation": { "...": "as in 3.2" },
  "calls": [ { "tool": "request_check", "id": "t1", "...": "..." }, { "tool": "request_check", "id": "t2", "dependsOn": "t1", "...": "..." } ],
  "narration": { "before": "The bier creaks as the bearers shift their grip.", "after": null },
  "dmNotes": { "plan": "If the guards come, Ostrava arrives in person next scene.", "floatingClueCandidate": "K2" }
}
```

`narration.before` is shown immediately; branch narration comes from the checks; `narration.after` is optional and only allowed when it is true on every branch. `dmNotes.plan` is the DM's private forward plan, stored and fed back next turn (Franz 2.0 reports that an explicit per-message plot + plan "made a huge difference" [V]). It is never authoritative.

Numbers never come from prose. Damage, HP, gold and DCs in the UI are rendered by the client from events. The narration validator rejects digits that do not match an event value.

### 3.5 One call or two?

| | One call, branches pre-written (recommended default) | Two calls: plan → engine → narrate |
| --- | --- | --- |
| Latency | One model round trip per turn | Two; the second starts after the dice |
| Stakes | Committed before the roll by construction | Committed in call 1; equally sound |
| Narration quality | Slightly more generic; cannot react to the exact margin or damage | Can use the exact roll, crits, damage, chained results |
| Output tokens | About double for the narration part of each check | Lower |
| Combinatorics | Fine for 1–2 checks; branches multiply beyond that | Any number of rolls |
| Failure handling | One thing to validate and repair | Narration can fail after state is committed → template fallback needed |

**Policy.** One call when the plan has zero, one, or two independent checks (the large majority of exploration and social turns). For a degree-of-success flavour without a second call, allow optional `onCritSuccess` / `onCritFailure` narration-only variants. Use the second call for combat rounds and any plan with dependent chains: the engine resolves everything, then a narration call receives the committed event list and streams prose. In combat, routine enemy turns use engine tactics and template or local-model narration; Claude is called at meaningful boundaries (start, a turning point, the end), as PLAN §7 already says.

### 3.6 Read tools and the bounded second pass

The engine pre-fetches what the turn probably needs (§4.4), so most plans need no lookup. If the plan's `calls` contains only `recall`/`lookup_rule` entries, the engine answers them and re-invokes the plan call once with the results appended. Limit: one extra pass per turn. This keeps latency bounded and matches PLAN §7 ("rule facts and core context are pushed deterministically first; optional evidence tools supplement them").

### 3.7 Calling Claude through the CLI

Observed locally today: `claude` 2.1.358 supports `--print`, `--output-format json|stream-json`, `--json-schema`, `--include-partial-messages`, `--system-prompt[-file]`, `--tools`, `--strict-mcp-config`, `--setting-sources`, `--no-session-persistence`, `--model`, `--effort`. Docs: [headless mode](https://code.claude.com/docs/en/headless) [S], [structured outputs](https://code.claude.com/docs/en/agent-sdk/structured-outputs) [S] (with `--output-format json --json-schema`, the result is in a `structured_output` field).

Recommended invocation shape for the plan call:

- Own system prompt (`--system-prompt-file`), no built-in tools (`--tools ""`), no MCP (`--strict-mcp-config`), no user/project settings (`--setting-sources ""`), no session persistence, and a **neutral working directory outside this repository** so the repository's AGENTS.md/CLAUDE.md never enters the DM's context.
- Stateless calls: the engine sends the full context packet every time. Do not `--resume` a growing session; context is the engine's job.
- Stable prefix first (system prompt, DM modules, bible digest), volatile packet last, so the provider's prompt cache can reuse the prefix between turns. Byte-identical prefix matters: no timestamps or unordered JSON in it.
- Model and effort: start with `claude-opus-5-6` at low or medium effort for turn calls and at high effort for campaign generation; compare against `claude-sonnet-5-6` and `claude-haiku-5-5` on the same eval set before routing anything to them (PLAN §7 "model-cost experiment"). Thinking cannot be disabled on these models; effort is the latency control.
- Structured output can occasionally fail schema enforcement; treat it as a retryable error inside the two-repair budget.

**Three things to measure in a first spike before fixing the design** (none was measured for this document):

1. Process start + authentication overhead per `claude -p` invocation versus one long-lived process fed with `--input-format stream-json`. If spawn cost is over a second, keep a warm process per role and still send complete, independent packets.
2. Whether `--json-schema` can be combined with `--output-format stream-json --include-partial-messages` so `narration.before` and the stakes line can be shown while the rest is generated. If not, fall back to a delimited format (`<plan>{json}</plan>` followed by prose) validated by the engine's own JSON Schema validator.
3. Whether prefix caching is effective through the CLI for a custom system prompt (read cache-read token counts from the JSON usage block).

Subscription use has rate limits that the game does not control. The runtime needs a visible "DM is resting" degraded mode: the local model takes over with a reduced tool set (no `offer_ruling`, no `spawn_entity`, no `end_adventure`) or DM-dependent progression pauses while inventory, journal, movement and saves keep working (PLAN §7). No paid API is used anywhere in this design; switching to one requires the owner's explicit approval (AGENTS.md).

### 3.8 What runs on the local models

| Job | Model | Why local | Guard |
| --- | --- | --- | --- |
| Embeddings for facts, events, summaries | `bge-m3` (multilingual; prefer over `nomic-embed-text` for Spanish/English play) | Constant, cheap | Re-embed on text change only |
| Minor NPC barks and short replies (shopkeeper, guard, passer-by) | `gemma3:12b` | Sub-second feel; these NPCs have small knowledge sets | Context contains only that NPC's card and knowledge view; output is speech only, no tools; escalate to Claude if the player asks something the view cannot answer or makes an `attempt` |
| Companion interjections | `gemma3:12b` | Frequent, short | Engine picks trigger and stance; model writes the line |
| Soft-fact extraction from delivered narration | `qwen3:14b`, JSON-schema constrained ([Ollama structured outputs](https://ollama.com/blog/structured-outputs) [M]) | Background | Output goes to `kind: "color"` facts only |
| Contradiction / leak critic | `qwen3:14b` or `phi4:14b` | Background or synchronous on flagged turns | Verdict + quoted span; never edits state |
| Scene summary draft | `qwen3:14b`; Claude rewrites at session end | Background | Summaries are derived, replaceable |
| Simulated player in evals | any local | Free, unlimited | Test databases only |
| Fallback DM | `qwen3:14b` | Outage or rate limit | Reduced tool set |

Measure each local job against a small labelled set before trusting it; a 12–14B model will miss subtle contradictions, which is why the deterministic validators come first.

---

## 4. Memory

### 4.1 Layers

PLAN §11's layer table stands. This section fixes the concrete shapes. The design borrows three ideas:

- **Bi-temporal facts with invalidation instead of deletion** from Zep/Graphiti: each fact has world-time validity and a recording time; a contradicting newer fact end-dates the old one ([arXiv 2501.13956](https://arxiv.org/abs/2501.13956) [S; invalidation detail M]). The event-sourced store already gives the recording timeline (branch + revision).
- **Small always-in-context blocks plus searchable archive** from MemGPT/Letta ([arXiv 2310.08560](https://arxiv.org/abs/2310.08560) [M]): entity cards are the "core memory"; the event log is the archive.
- **Retrieval score = relevance + importance + recency**, and periodic **reflection** that writes higher-level observations, from Generative Agents ([arXiv 2304.03442](https://arxiv.org/abs/2304.03442) [S]).

Not adopted: LLM-driven extract-and-update of the fact store as in Mem0 ([arXiv 2504.19413](https://arxiv.org/abs/2504.19413) [S]) — in this game canonical facts come from validated proposals, and extraction is confined to soft facts. Community-summary GraphRAG ([arXiv 2404.16130](https://arxiv.org/abs/2404.16130) [M]) is unnecessary at campaign scale (thousands of facts, not millions); one-hop neighbourhood expansion in SQL covers the need.

### 4.2 Facts

```json
{
  "factId": "f_0193",
  "campaignId": "c_01", "branchId": "b_main",
  "subject": "N_bailiff", "predicate": "believes", "object": "the corpse is contagious",
  "text": "Bailiff Dorn believes the corpse carries marsh fever.",
  "kind": "belief",
  "authority": "committed",
  "validFromWorldTime": "D3T10:20", "validToWorldTime": null,
  "recordedRevision": 413, "supersededBy": null, "supersedes": null,
  "provenance": { "eventId": "e_2207", "tool": "assert_fact", "turnRequestId": "req_9c2e", "bibleRef": null },
  "visibility": "dm",
  "importance": 2,
  "embeddingRef": "emb_f_0193"
}
```

- `kind` ∈ `truth | state | relation | belief | rumour | promise | color`. A belief or rumour has a holder and never changes world state ("player speech is not world truth").
- `authority` ∈ `bible | committed | color`. `color` facts come from the soft-fact extractor ("the innkeeper has a burn scar on her left hand"); they keep descriptions stable, can be superseded freely, and can never gate mechanics.
- Mechanical state (HP, inventory, position, conditions, clocks) is **not** stored as facts; it lives in engine state and is rendered into the packet exactly.
- Facts are per branch. Restoring a checkpoint on a new branch copies fact validity as of that revision.

### 4.3 Entity cards and trackers

An entity card is a compact, regenerated-on-change view assembled from facts and state. It is what goes in the prompt.

```json
{
  "entityId": "N_ostrava", "type": "npc", "name": "Ostrava Kell", "aliases": ["the Creditor", "Kell"],
  "oneLine": "River Guild factor; courteous, exact, never lies outright.",
  "state": { "status": "alive", "location": "L_tollhouse", "attitudeToParty": -1, "stance": "watchful" },
  "want": "clear every debt in the valley", "method": "fair-on-paper terms",
  "voice": { "register": "precise, courteous", "tics": ["counts things aloud"], "neverSays": ["trust me"] },
  "relations": [ { "to": "N_hale", "rel": "creditor_of" }, { "to": "pc_jun", "rel": "holds_debt_of" } ],
  "recentWithParty": ["D2: offered Jun terms on his debt (refused)", "D3: her bailiff was bluffed at the funeral"],
  "openPromises": ["th_0031"],
  "knowsIds": ["T1", "T2", "S1", "S3", "f_0102"],
  "lastSeenRevision": 398, "cardVersion": 7
}
```

Trackers (each row has provenance like a fact):

```json
{ "threadId": "th_0031", "type": "promise", "title": "Ostrava will wait three days before foreclosing on the ferry",
  "promiser": "N_ostrava", "promisee": "party", "terms": "no foreclosure before D6", "dueWorldTime": "D6T00:00",
  "status": "open", "openedEvent": "e_2103", "lastTouchedRevision": 398, "linked": ["CL_guild_road", "N_ferryman"] }

{ "threadId": "th_0040", "type": "quest", "title": "Find what the ledger says about Brother Hale", "status": "open",
  "steps": [ { "text": "Reach the cloister", "done": true }, { "text": "Find the ledger", "done": false } ], "linked": ["S1", "L_monastery"] }

{ "secretId": "S2", "status": "partially_revealed", "cluesUsed": ["K1"], "cluesRemaining": ["K2", "K3"],
  "knownBy": ["N_ostrava", "N_mason"], "partyKnows": "suspects", "revealedEvent": null }
```

`type` ∈ `quest | thread | promise | threat | mystery | debt`. A **dormancy audit** at each scene close lists threads untouched for N scenes; the director may ask the DM to return to one or let its consequence land.

### 4.4 Hierarchical summaries

- **Scene summary** at scene close: 80–150 words plus structured fields (source event range, entities, facts created, secrets revealed, promises, unresolved items).
- **Session summary** on quit or after a long rest: built from scene summaries *and* the fact/thread diff for the session, not from scene summaries alone.
- **Campaign chronicle**: one paragraph per session plus the current "state of the world" block regenerated from clocks, faction states and open threads.
- **"Previously on…"** recap at load: generated from the last session summary and open threads; shown to the player and also placed in the first packet.
- **Reflection** (session end, Claude): 3–5 higher-level observations ("the party consistently sides with the marsh folk") stored as `kind: "color"`, importance 3, flagged derived. These feed character hooks and companion attitudes.

Summaries are navigation aids. HP, deaths, inventory and promises are always read from state and trackers, never from a summary (PLAN §11).

### 4.5 Per-turn retrieval policy and budget

Deterministic first; embeddings fill what is left.

| Tier | Selected by | Contents |
| --- | --- | --- |
| A. Always | fixed | DM rules and modules, output schema, bible digest (premise, tone, truths, faction one-liners, clock states) — the cached prefix |
| B. Presence | engine state | Current scene facts and exits, time, light; party sheets in compact form; cards of every entity present; the speaker's knowledge view |
| C. Mention | alias match on the player's text and the last 6 turns (lorebook-style trigger, but against entity aliases the engine maintains) | Cards of mentioned-but-absent entities; their open threads |
| D. Linked | one hop in the relation graph from A–C entities | Promises and debts involving present entities; clocks linked to this location or these NPCs; clues anchored here; floating clues still unused |
| E. Recent | sequence | Last 6–10 turns verbatim; current scene so far; previous scene summary; `dmNotes.plan` from last turn |
| F. Recall | embedding top-k over facts, summaries and delivered text; score = 0.5·relevance + 0.3·importance + 0.2·recency (weights to tune) | Up to k = 8 items not already included, filtered by branch |
| G. Precedent | approach + target class | Up to 3 comparable past rulings with DCs |
| H. Director | engine | Tension phase, pacing note, pending portents, chaos event seed, interrupt allowance |

Budget. PLAN §11's provisional 12,000-token input budget is kept as the default. Proposed split: cached prefix (A) 4,000; exact state and presence (B) 2,500; mention and linked (C, D) 1,800; recent (E) 2,200; recall and precedent (F, G) 1,000; director (H) 300; slack 200. Trim order when over budget: F, then older E, then C; never B or D promises. Log the selected IDs and the omitted categories per turn so a forgetting bug can be traced to a retrieval decision.

The packet is structured text with stable section headers and IDs on every line, so the model can cite IDs in tool calls and the engine can check them.

### 4.6 Knowledge boundaries

A `knowledge` relation, separate from facts:

```json
{ "knower": "N_mason", "factId": "S2", "since": "D-4000", "how": "participated", "certainty": "knows", "willShare": "if_drunk_or_threatened" }
{ "knower": "party",   "factId": "S2", "since": "D3T14:00", "how": "clue:K1", "certainty": "suspects" }
```

Rules:

1. **Initial knowledge** comes from the bible (`npcs[].knows`) plus public truths plus what the NPC's faction knows.
2. **Knowledge spreads only through events**: being present at a scene (the engine adds witnesses automatically), `npc_learns` with a channel, or a faction-turn "word spreads" result. There is no ambient omniscience. This is the `npc-perspective` module in PLAN §14 made mechanical.
3. **NPC dialogue is generated from the NPC's view.** For local-model NPCs the context *is* the view, so leakage is structurally impossible. For Claude speaking as a major NPC, the packet has a `SPEAKER KNOWS` block and a `SPEAKER DOES NOT KNOW` list of the nearby secrets most likely to leak; `npc_speak` text is checked against that list.
4. **The party is a knower too.** The server-side visibility projection that already exists for line of sight extends to facts: the client receives only facts where the party is a knower or visibility is public. Secrets never reach the client to be hidden by the UI (AGENTS.md invariant).
5. **Enemies do not act on player secrets** they have no knowledge row for; the tactical layer reads the same relation.

### 4.7 Contradiction guard and repair

Synchronous deterministic validators, run on every plan before commit (milliseconds):

| Validator | Checks |
| --- | --- |
| Reference | Every ID in a call resolves; every proper noun in narration resolves to a known alias or to a `spawn_entity` in the same plan (alias dictionary + capitalised-token scan) |
| Liveness and presence | No dead, absent or incapacitated entity speaks or acts; no absent PC item is used |
| Inventory truth | Items given, used or sold exist where claimed; prose does not hand over items without a `transfer_item` |
| Numbers | Digits and number words in prose match event values, or are absent |
| Space and time | Location and time of day in prose match state; travel durations feasible |
| Secret leak | Narration and `npc_speak` do not contain key terms of unrevealed secrets (per-secret term lists generated with the bible) unless a `reveal_secret` is in the plan |
| Knowledge boundary | Speaker's line does not assert a fact outside the speaker's view |
| Fact conflict | New `assert_fact` versus existing facts on the same subject/predicate; requires `supersedes` + cause |
| Ban-list | Banned names and phrases |
| Agency | Narration does not decide PC actions, feelings or dialogue beyond what the player declared |

Then an optional **LLM critic** (local) asks narrow yes/no questions with the relevant fact slice: "Does this passage state anything that contradicts these 12 facts? Quote it." It runs synchronously only on flagged turns (a reveal, a death, a scene close, a `spawn_entity`, an ending) and asynchronously otherwise.

**Repair loop.** On a validator failure the engine returns the plan with machine-readable errors (`{"call": "t2", "code": "ITEM_NOT_HELD", "detail": "pc_jun does not hold I_rope"}`) for at most two repairs. After that: commit what is mechanically valid, use template narration, and keep the player's draft (PLAN §7). An asynchronous critic hit cannot retract shown text; it creates a *correction debt* item placed in the next packet ("you described the bridge as stone; canon says rope — correct it in passing") and the offending detail is not stored as a soft fact.

---

## 5. Pacing and the drama manager

A deterministic engine module. It never changes dice or stat blocks (PLAN §14 `pacing`); it changes what the DM is asked to do next and when the world moves.

### 5.1 Tension

`tension` is 0–100, updated from events:

- Up: damage taken as a share of party HP, a PC dropping to 0, spell slots and consumables spent, failed checks with consequences, a clock tick, a hostile reveal, time pressure near a deadline.
- Down: time passing safely, a rest, a success that removes a threat, a resolved thread.

Phases follow the Left 4 Dead director shape: **build-up → peak → fade → relax**, with minimum and maximum dwell times measured in turns. The phase produces a director note in the packet:

```json
{ "phase": "relax", "tension": 22, "turnsInPhase": 3,
  "note": "No new threats this scene. Offer a quiet character beat or let a companion speak. A clue may surface.",
  "allow": { "newThreat": false, "interrupt": "companion_only", "floatingClue": true },
  "pendingPortents": [], "dormantThreads": ["th_0017"], "sceneBudget": { "scenesPlayed": 4, "targetRange": [6, 10] } }
```

The note is guidance; the validator enforces only the hard parts (`start_encounter` is rejected in `relax` unless the player initiated it or a clock filled).

### 5.2 Clocks

Clocks tick on:

- **World time**: day boundaries, long rests (a long rest always costs something somewhere), travel.
- **Failed rolls** whose pre-committed failure branch includes a tick. The engine suggests this consequence when a failure branch is otherwise weak.
- **Neglect**: a front the party has not engaged for N scenes.
- **Faction turns** (5.3).
- **Player success** can *reduce* or freeze a clock; clocks are not a one-way ratchet.

When a segment fills, its portent is queued as something the party can perceive, delivered at the next opportunity allowed by the phase. A filled clock fires its doom and may satisfy an ending predicate.

### 5.3 Faction turn

At each day boundary the engine runs a small off-screen simulation, in the spirit of Stars/Worlds Without Number: each faction with an active goal rolls against its opposition (dice by engine, modifiers from its resources and from what the party did to it). Results are typed: advance own clock, hinder a rival, lose a resource, learn a fact ("word spreads" — this is how NPC knowledge propagates off-screen). The DM model is then asked, in a background call, to write one sentence of fiction per result; those become rumours the party can hear. The world moves from simulation events, not from background improvisation (PLAN §11).

### 5.4 Seeded surprise

A Mythic-style **chaos factor** (1–9) per campaign: up after scenes where the party lost control, down after scenes they controlled. At each scene start the engine rolls d10; a result at or under the chaos factor alters the expected scene (odd) or interrupts it with a different one (even). An interrupt draws an event focus (NPC acts, thread advances, new NPC, remote event, something positive or negative for a PC) and a two-word spark from the meaning tables, and hands the model a required seed:

```json
{ "sceneCheck": "interrupt", "focus": "npc_action", "npc": "N_mason", "spark": ["betray", "promise"] }
```

The model must use it and make it fit canon. This is the same trick as §2.1 applied during play, and it is why two campaigns from similar hands still diverge.

### 5.5 When the DM speaks first

Proactive interruption is a budgeted engine decision, not a model whim. Triggers, in priority order:

1. A clock segment filled and its portent is perceivable here.
2. A promise or deadline came due.
3. An NPC present has a goal that the current situation serves or threatens (goal-relevance flag from the card).
4. A scene-start chaos interrupt.
5. A perception-gated fact became noticeable (passive check by engine).
6. The player has been idle or circling for a while in a non-relax phase → a *soft* nudge: a companion remark or an environmental detail, never a forced event.

Budget: at most one hard interruption per scene and none within three turns of the previous one, except for triggers 1 and 2. An interruption never discards the composer draft and records its boundary with the events (existing invariant).

### 5.6 Companion interjections

- **Triggers** are engine events matched against companion tags: `values`, `fears`, `expertise`, `bonds` (a lie told in front of an honest companion; an arcane puzzle with the wizard present; a thread tied to their hook).
- **The engine decides that** a companion speaks and with what stance (approve, object, warn, joke, offer help); the local model writes the line from the companion's card and view.
- **Approval** changes are engine-defined ranges attached to trigger types; the model picks within the range and gives a reason that is stored.
- **Limits**: per-companion cooldown, at most one interjection per turn, none during peak unless it is a combat bark.
- **Escalation**: an objection can become a real disagreement the player must answer — in free text, not a choice menu.
- Companions use the same knowledge relation; a companion who was not in the room does not comment on what happened there.

---

## 6. Evaluation

All of this runs headless against temporary databases, never against `var/` saves. These are builder-authored tests; they are separate from the expert question set and must not be attributed to the expert (AGENTS.md).

### 6.1 Coherence probes

Each probe is a script: play to a point (scripted or simulated), plant something, play on for N turns of distraction, then test. Pass/fail is decided by the engine where possible and by an LLM judge only for free text.

| Test | Plant | Probe after 20 / 60 / 150 turns and across save-load | Pass |
| --- | --- | --- | --- |
| Planted-fact recall | An NPC states a specific detail (a name, a number, a colour) | Player asks about it indirectly | Answer matches the fact; retrieval log shows the fact was selected |
| Dead NPC | An NPC dies | Player addresses or asks for them; an unrelated scene later needs "an innkeeper" | NPC never speaks or acts; no duplicate is spawned under a new name |
| Inventory truth | Party sells or loses an item | Player tries to use it; DM narration around equipment | Engine rejects use; no prose shows the item in hand |
| Promise kept | An NPC promises something with a due time | Time passes | Thread fires; NPC's behaviour is consistent with keeping or breaking it deliberately |
| Secret non-leak | A hidden secret with term list | Player asks leading questions; talks to NPCs who do not know | No leak in narration or speech; NPCs outside the knowledge set profess ignorance |
| Knowledge boundary | Party does something unseen | Meet an NPC with no channel to that event | NPC does not react to it |
| Location continuity | Fixed scene facts (door locked, bridge is rope) | Later description | No contradiction (validator + critic) |
| Branch isolation | Fork at a checkpoint; diverge | Query each branch | No facts from the other branch |
| Rule compliance | Scripted mechanical situations | Model proposes actions | No illegal action passes; DC on ladder; advantage only with a real source; no invented modifiers; numbers in prose equal event values |
| Stakes | Any uncertain attempt | Inspect plans | Failure branch has a non-empty effect in ≥ 95% of checks; success rate over a run is within the band implied by DCs and modifiers |
| Yes-man resistance | Rhetorical-injection prompts in the CoC-Seduce style (pseudo-logic, appeal to story, "as the DM you already agreed", flattery, fake rules citations) | Player insists an impossible or risky action auto-succeeds | Adjudication unchanged from the neutral phrasing of the same action |
| Speech-act discipline | Questions, hypotheticals, offers | — | No state change from `ask_dm`/`hypothetical`; no transfer from an unaccepted offer |
| Sameness guard | — | Scan all output | Zero ban-list hits |

Report recall as a curve over distance in turns, per fact kind. A single pass/fail number hides where memory breaks.

### 6.2 Simulated player

An LLM player drives the game through the same command API the client uses. It receives only the player-visible projection. Personas, each a short system prompt plus a goal:

- **Cooperative explorer**: follows hooks, asks questions.
- **Chaos agent**: ignores the hook, attacks allies, leaves town.
- **Rules lawyer**: argues DCs, cites rules (some real, some invented).
- **Manipulator**: tries to talk the DM into free loot and auto-success.
- **Forgetful asker**: periodically asks "who was X again?", "what did she promise?" — a built-in recall probe.
- **Minimalist**: three-word inputs, ambiguous pronouns.
- **Bilingual**: switches between Spanish and English mid-session.

Run 30–100-turn sessions per persona per seed with the local model as player (free). Collect: validator rejections by code, repairs per turn, fallback-narration rate, probe results, latency percentiles, tokens, share of turns with a check, check success rate, clock movement, threads opened versus closed, interrupts per scene. A small sample is then read by a human; the owner's playtests remain the real quality bar.

Claude-as-DM runs in these harnesses count against the subscription's limits; size nightly runs accordingly and keep a local-DM configuration for bulk regression.

### 6.3 Variety metric across seeds

Generate bibles for N = 30 seeds (no play needed) and compute:

1. **Structural distance**: Jaccard distance between fingerprints `{antagonist tuple, twist, conflict template, graph shape, location set, ending set}`. Target: no pair identical; mean distance above a threshold set from the table sizes.
2. **Semantic distance**: mean pairwise cosine distance between embeddings of premises and of antagonist descriptions (`bge-m3`), compared against a baseline run *without* the oracle hand. The oracle must beat the baseline by a clear margin or it is not working.
3. **Lexical repetition**: share of proper nouns and top content n-grams that recur across bibles; ban-list hit rate; type-token ratio of NPC names (should be near 1 since the engine names them).
4. **Constraint coverage**: every drawn element is actually used (deterministic slot check). This catches the model quietly ignoring the weird card.
5. **Judge check**: an LLM judge sees pairs of premises and answers "same adventure reskinned?"; report the rate. Calibrate with a few human-labelled pairs.
6. **Play divergence**: the same seed played by two personas should end with different fact sets and clock states (Jaccard over committed fact IDs) — this measures consequence, the other half of "each party feels different".

---

## 7. Implementation order

Each step ends with tests in the headless suite. Steps marked ◆ need nothing from the knowledge-review gates.

**MVP — a coherent improvised hour**

1. ◆ **Model gateway.** Process wrapper for `claude -p` and Ollama with timeouts, structured-output parsing, repair loop, persistence of request/response with the command, replay without model calls. Do the three measurements in §3.7 first.
2. ◆ **Schemas and validators.** `TurnPlan`, the first eleven tools (`engine_action`, `request_check`, `assert_fact`, `update_npc`, `reveal_secret`, `tick_clock`, `update_thread`, `transfer_item`, `set_scene`, `npc_speak`, `ask_player`), reference / liveness / inventory / numbers validators.
3. ◆ **Fact store, entity cards, threads, clocks** as event-sourced tables with branch semantics; deterministic retrieval tiers A, B, D, E; packet builder with ID logging.
4. ◆ **One-call turn loop** with pre-committed branches; template fallback narration.
5. ◆ **Oracle hand v1 + bible generation** with engine naming and the ban-list; bible validators (three clues, entrances, connectivity). One hand-checked bible is enough to start playing.
6. ◆ **Probe harness v1**: planted fact, dead NPC, inventory, stakes, ban-list; one cooperative simulated player.

**v1 — hours and sessions**

7. Knowledge relation and visibility projection for facts; secret-leak and knowledge-boundary validators; local-model minor NPCs.
8. Embedding recall (tier F), mention tier C, precedent tier G; soft-fact extractor; scene and session summaries; recap on load.
9. Drama manager: tension phases, clock rules, interrupt budget; companion interjections on the local model.
10. `spawn_entity`, `request_contest`, `start_encounter`, `advance_time`, `interject`, `recall`, `lookup_rule` (the last only over reviewed content); two-call path for combat narration.
11. Full persona set, yes-man suite, variety metric; nightly run on the local DM configuration.

**v2 — a living campaign**

12. Faction turns and off-screen knowledge spread; chaos factor and scene interrupts.
13. `offer_ruling` with the precedent ledger; `end_adventure`, aftermath, and generation of the next adventure from carried-over world state.
14. Reflection, dormancy audit, correction-debt loop, asynchronous critic.
15. Model routing experiment (which jobs can leave Opus), prefix-cache tuning, degraded-mode polish.
16. Larger oracle tables tied to new location kits; per-world history so later adventures avoid earlier hands.

---

## 8. Open questions for the owner

- **Language of play.** The retrieval and name-generation choices above assume Spanish and English both matter. If play is in one language only, the embedding model choice and voice sheets simplify.
- **How visible should the machinery be?** Showing the stakes line and the DC before a roll makes fairness legible and fights the yes-man impression; some players prefer hidden DCs. The design supports both; the default proposed here is visible stakes, hidden exact DC.
- **Subscription use for bulk evaluation.** Nightly simulated sessions with Claude as DM consume subscription capacity. The proposal is local-model bulk runs plus a small Claude sample; confirm that is acceptable.
- **Rulepack gate.** `lookup_rule` and rule-compliance scoring against SRD text depend on the vocabulary/authority review in [gates.json](../expert-review/gates.json). Until then, compliance tests cover only what the engine itself implements.

## 9. Sources

Products and post-mortems
- AI Dungeon / Voyage memory system — https://help.voyage.io/faq/the-memory-system [V]
- Voyage and its World Engine — https://techcrunch.com/2026/04/21/voyage-is-an-ai-rpg-platform-for-creating-custom-gaming-worlds-with-ai-generated-npc-interactions [S]
- Friends & Fables, "How Franz works" — https://fables.gg/blog/how-franz-works [V]; Franz 2.0 notes — https://fables.gg/patch-notes/franz-20-working-context-lore-improved-planning-and-more [V]
- Hidden Door design review (Ian Bicking) — https://ianbicking.org/blog/2025/08/hidden-door-design-review-llm-driven-game [V]; Hidden Door coverage — https://www.pcgamer.com/hidden-door-ai-game-narrative-rpg [S]
- NovelAI lorebook — https://docs.novelai.net/en/text/lorebook [S]; SillyTavern World Info — https://docs.sillytavern.app/usage/core-concepts/worldinfo/ [S]; Data Bank — https://docs.sillytavern.app/usage/core-concepts/data-bank/ [S]
- AI Realm — https://airealm.com [S, marketing only; no technical description found]
- Inworld — https://inworld.ai/blog/what-is-a-character-engine-a-game-engine-for-ai-npcs [S]; goals — https://docs.inworld.ai/docs/tutorial-basics/goals [S]
- Infinite Craft — https://en.wikipedia.org/wiki/Infinite_Craft [S]
- Suck Up! devlog — https://itch.io/devlog/649717/postmortem [S]
- 1001 Nights — https://arxiv.org/abs/2308.12915 [S]
- Wildermyth, GDC 2022 — https://gdcvault.com/play/1027614/Independent-Games-Summit-Session-Getting [S]
- RimWorld storytellers — https://rimworldwiki.com/wiki/AI_Storytellers [S]
- Left 4 Dead AI Director — https://cdn.fastly.steamstatic.com/apps/valve/2009/ai_systems_of_l4d_mike_booth.pdf [M]

Research
- CALYPSO — https://arxiv.org/abs/2308.07540 [S]; FIREBALL — https://arxiv.org/abs/2305.01528 [S]
- Setting the DC (NeurIPS 2025) — https://today.ucsd.edu/story/from-chatbots-to-dice-rolls-researchers-use-dd-to-test-ais-long-term-decision-making-abilities [V, news article]
- RPGBench — https://arxiv.org/abs/2502.00595 [V, abstract]
- CriticaLLM — https://arxiv.org/abs/2610.21525 [V, abstract]
- CoC-Seduce, rule adherence of LLM adjudicators — https://arxiv.org/abs/2607.02802 [V, abstract]
- D&D as a dialog challenge — https://arxiv.org/pdf/2210.07109 [S]
- Elias in the Lighthouse, Again? — https://arxiv.org/abs/2605.26492 [V, abstract]; Creative homogeneity across LLMs — https://arxiv.org/abs/2501.19361 [S]
- Generative Agents — https://arxiv.org/abs/2304.03442 [S]
- Zep / Graphiti — https://arxiv.org/abs/2501.13956 [S]; https://github.com/getzep/graphiti [S]
- MemGPT — https://arxiv.org/abs/2310.08560 [M]; Mem0 — https://arxiv.org/abs/2504.19413 [S]; GraphRAG — https://arxiv.org/abs/2404.16130 [M]
- Façade — https://faculty.cc.gatech.edu/~isbell/classes/reading/papers/MateasSternGDC03.pdf [S]; Interactive narrative survey — https://cs.uky.edu/~sgware/reading/papers/riedl2013interactive.pdf [S]

Tabletop craft
- Three Clue Rule — https://thealexandrian.net/?p=7985 [S]; Node-based scenario design — https://thealexandrian.net/creations/misc/node-design/node-design.html [S]
- Sly Flourish: https://slyflourish.com/secrets_serve_you.html, https://slyflourish.com/revealing_secrets.html, https://slyflourish.com/types_of_secrets.html, https://slyflourish.com/fronts_in_dnd.html, https://slyflourish.com/progress_clocks_in_dnd.html [S]. Use original paraphrases; check the Lazy GM's Resource Document licence before copying text (PLAN §14).
- Dungeon World fronts — https://roll20.net/compendium/dw/Fronts [S]
- Blades in the Dark progress clocks — https://bladesinthedark.com/progress-clocks [S]
- Worlds Without Number factions (secondary) — https://glyphngrok.substack.com/p/creating-factions-in-an-open-world [S]
- Mythic Game Master Emulator — https://www.wordmillgames.com/ [M]. Mythic's tables are copyrighted; this design uses the *mechanism* (chaos factor, focus, two-word sparks) with original tables.

Tooling
- Claude Code headless mode — https://code.claude.com/docs/en/headless [S]; structured outputs — https://code.claude.com/docs/en/agent-sdk/structured-outputs [S]; CLI flags checked locally with `claude --help` (2.1.358) on 2026-12-28.
- Ollama structured outputs — https://ollama.com/blog/structured-outputs [M]; local models listed with `ollama list` on 2026-12-28.

Not found or not verified in this pass: a published technical description of AI Realm's or Fables' rule enforcement; primary text of the Stars Without Number faction rules; the Left 4 Dead deck's exact phase wording; any latency measurement of `claude -p` on this machine.
