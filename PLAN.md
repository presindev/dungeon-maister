# Dungeon mAIster — implementation plan

**Status:** first local engineering slice implemented on 2026-09-09 at user request; validation in progress. Expert response remains pending, with no approved ontology, graph population or SRD rulepack. See `docs/expert-review/gates.json` and `README.md`.  
**Prepared:** 2026-09-09.  
**Vision:** a living, illustrated tactical adventure in which an LLM runs the world, a deterministic engine enforces the rules, and every decision leaves a durable mark on the campaign.

## 1. The experience we are building

You open a shelf of campaign books. Each has its own title, party portrait, location, playtime, and last meaningful decision. Choose one and the map comes alive exactly where you left it. A short recap recalls what matters now. Your party is visible in the world; you move, inspect objects, talk, sneak, fight, and make consequential decisions through natural language and game controls.

The Dungeon mAIster speaks in brief scene captions, NPC exchanges, and occasional dramatic interludes. Most of the screen is the game. Free-form natural language is the primary interface for NPC conversations, roleplay, questions to the DM, and declarations of creative actions. The map, characters, movement, and animations remain a fully playable visual world; avoiding a chatbot-only presentation does not mean restricting conversation to menus.

**Example of the intended payoff:** in an original adventure provisionally called *The Bell Beneath the Marsh*, you rescue a ferryman instead of chasing a thief. Later, you enter a flooded shrine. The ferryman remembers the rescue and reveals a second entrance. You can negotiate with the shrine's guardian, steal its bell, or fight. The DM adapts the situation; the map contains actual entrances, the bell is an actual item, and any combat uses actual rules. Reload tomorrow and all of those facts still hold. This is an illustrative scenario, not a fixed adventure we will force every campaign to follow.

The impressive part should be visible consequence: different situations, tactical spaces, characters, and endings, with continuity that survives saves and long sessions.

## 2. Confirmed direction and remaining defaults

The user has established D&D rules, an LLM DM, runtime variety, a visual game, deterministic mechanics, multiple saves, long-term memory, and an initial 3–4 hour adventure. The latest discussion confirms:

- NPC and DM interaction uses free-form natural language, with no predefined dialogue options. Tactical controls complement it. An always-visible floating text bar lets the player address the DM at any time; the DM can proactively pause gameplay to announce something or initiate a conversation.
- Start with medieval fantasy; preserve the architecture for other settings later.
- Codex owns initial art direction and asset creation. A human artist joins after the prototype matures and replaces modules through a documented interface; hiring an artist is not a first-version dependency.
- Start with 3–4 hour adventures, but support both a multi-session overarching story and a persistent world with successive adventures. A surviving party can continue after an adventure ends.
- Build a manageable, compatible knowledge base and an evaluation workflow for a future D&D expert. Incorporate community DM practices into runtime behavior.

The user selected installed PC/Mac delivery on 2026-09-12, superseding the original desktop-browser target. The other accepted recommendations remain: single player with one protagonist and DM-managed companions, describe-or-generate creation, English/Spanish, text first, automated bookkeeping, pause on submission, reloadable checkpoints, and local development with an online DM. Model/cost selection will be measured rather than fixed now. Codex owns the initial visual direction. The primary acceptance criteria are **freedom during gameplay and an adventure that feels uniquely yours**.

| Decision | Proposed default | Why / consequence |
| --- | --- | --- |
| Platform | Installed PC/Mac game; current prototype remains browser-based | Owner decision 2026-09-12; keyboard and mouse first |
| Players | One player roleplays one protagonist; DM manages companions; player directs party tactics | Companions retain independent personalities and judgments |
| Rules | Revised D&D, pinned to SRD 5.2.1 | Current official openly licensed foundation [R1] |
| Presentation | Top-down pixel art, square tactical grid, atmospheric light and sound | Readable movement and modular animation |
| First theme | Original medieval fantasy | Concentrates effort on one coherent asset kit |
| First campaign | 3–4 hours, level 1–3 content scope | A complete adventure before a large world |
| Language | English and Spanish; explicit campaign language, natural language switching supported | English canonical rule IDs stay stable; translate presentation |
| DM provider | Replaceable server-side model adapter; select model through evals | No permanent dependency on one model or conversation service |
| Budget | Measure per campaign; configurable spending cap | Dollar target and acceptable wait times need agreement |
| Saving | Multiple campaigns, autosave, named checkpoints, export/import | Saves belong to the player and survive model changes |

No further product interview is required before reviewing this plan. Measure the model/latency/cost tradeoff with a bounded experiment; agree an actual spending cap before paid execution. Expert advice may refine adjudication and coverage. Tone is selectable, with a warm, intelligent, articulate, imaginative, and funny DM persona throughout. Exact content counts and budgets below are initial engineering targets to validate, not measured results.

Native desktop packaging is now part of the product target. Cooperative multiplayer remains a later option. Text input comes first; voice is deferred. Autosaves and freely reloadable checkpoints are the default.

## 3. Rules fidelity and source policy

The official SRD page currently identifies **5.2.1** as the latest download. The SRD and official conversion guide have been downloaded into `manuals/`; source links, purposes, and SHA-256 hashes are in [manuals/README.md](manuals/README.md). The SRD is the proposed implementation corpus; the guide is migration reference. [R1, R2]

“Follows D&D” must mean something testable:

- Every enabled mechanical feature has an authoritative rule reference, a structured definition, an executable handler, and conformance cases.
- Each release declares its supported options. The first version supports a **subset faithfully**, not every D&D class, spell, and edge case.
- Generation cannot offer a character option, monster ability, item, or spell whose dependencies are unsupported. Unsupported content is visibly unavailable, never silently replaced with improvised rules.
- Published rules govern normal mechanics. The DM may adjudicate novel situations and introduce a contextual ruling beyond the book to support creative play, using validated effect primitives. Record the distinction between an official rule, discretionary application, and an original campaign ruling; never silently change the authoritative source or an already resolved result.
- Platform conventions, optional rules, and any future house rules are documented separately. A theme is not permission to change mechanics.
- Canonical rule data and engine code must agree. A disagreement is a defect requiring a rules/content update, not something the LLM arbitrates ad hoc.

The SRD is not the full commercial rulebook collection. Keep the prototype to that licensed corpus and original assets. Additional books/content are a separate, authorized expansion, with attribution and distribution terms checked. Preserve the SRD's required attribution in eventual credits and derivative content. [R1, R2]

Maintain a coverage matrix with `feature_id`, source/version/anchor, handler, dependencies, adjudication boundaries, enabled releases, and test IDs. Start with a dependency-closed set; a class is not “supported” if one of its mandatory features cannot run. Expand toward the full chosen SRD over subsequent releases, with high-level magic, unusual movement, and complex transformations treated as substantial milestones.

Updates create new rulepack versions. Existing campaigns keep their source hash, rulepack version, engine compatibility version, and optional-rule selections. New errata do not silently alter an ongoing game.

### Recommended source strategy: expand useful coverage, preserve one rules authority

The SRD is a reusable foundation of mechanics and game content. The full commercial books offer additional options and guidance; their contents are not all included in the SRD or covered by its reuse license. The official FAQ explains these exclusions. [R1] Recommend **SRD 5.2.1 as the initial mechanical authority**, enriched with separately curated DM guidance now, and compatible authorized rule supplements when they add specific desired features.

Use four source lanes:

| Lane | Treatment | Admission criterion |
| --- | --- | --- |
| Core rules | Pinned SRD and applicable official corrections | Exact version/scope, provenance, reviewed executable support |
| Optional rule/content packs | Same-edition authorized additions, enabled explicitly per world | Clear rights, dependency closure, conflict review, conformance tests |
| DM craft | Trusted author guidance, community practices, expert recommendations | Useful behavioral principle, source/attribution, applicability, behavior eval |
| Inspiration | Original or permitted setting ideas, motifs, scenario structures | No implied mechanical authority; no copying of protected settings/assets |

“As many sources as possible” becomes as many **useful compatible sources as we can validate**. Additional copies of a rule do not increase its authority. Register title, author/publisher, URL, access date, edition, version/hash, source lane, permission/reuse status, sections, supported features, and reviewer. A source can be relevant to one lane and inadmissible to another. Website availability or owning a book does not alone establish permission to redistribute its text in a product.

Admission pipeline: stage source → check rights and edition → extract candidate facts/practices → compare with existing canonical IDs → identify duplicates, dependencies, and contradictions → reviewer decision → evals → versioned release. Compare numerical fields and effect definitions mechanically; queue prose disagreements for review. Automatic checks cannot prove that all sources are noncontradictory. Retain unresolved alternatives as excluded candidates; never ask the runtime model to select whichever source feels plausible.

Precedence is explicit: the selected rules version plus its approved amendments governs mechanics; optional packs apply only within their declared scope; commentary explains but does not override. Older-edition material needs an explicit reviewed conversion and stays disabled until then. Conflicting advice can remain in different playstyle profiles, but only a compatible profile is loaded for a decision. An expert's house rule is labeled a house rule, never relabeled official D&D.

Control growth by ingesting supported feature families first, preserving complete original sources outside the active index, deduplicating facts by canonical identity, and limiting runtime retrieval by scope and budget. Each source expansion reports added coverage, conflicts/rejects, review effort, retrieval latency, and held-out regressions; defer sources whose value does not justify their maintenance cost.

## 4. Playable loop and interface

### Campaign creation

1. Choose a theme, tone, approximate length, challenge preference, and party style. Add a short custom premise or choose “Surprise me.”
2. The DM proposes an original situation: factions, stakes, locations, characters, secrets, and several plausible resolutions.
3. Code validates the adventure's mechanical content, map feasibility, dependencies, and starting party.
4. Show a spoiler-free campaign cover and generated party. Allow rerolling individuals and editing names/appearance without invalidating their sheets.
5. Materialize the opening scene. Prepare nearby content in the background and enter play.

### Exploration and social play

- Click-to-move and keyboard movement, party selection, formation/follow behavior, camera pan/zoom, fog of war, doors, containers, and inspectable scenery.
- Context actions on entities: inspect, interact, talk, use item, attack, and supported skill approaches. A journal records discovered clues and objectives.
- NPC conversations are free-form: type what your character says or does, and receive an in-character response grounded in the NPC's goals, knowledge, relationships, and current circumstances. No dialogue trees, suggested reply buttons, or mandatory persuade/bargain/threaten categories.
- Speak to the DM in natural language to ask about the scene or rules, describe an intention, or propose a creative approach. The player does not need to know the corresponding skill, command name, or implementation schema.
- Keep a visible speaker/addressee indicator (active character, selected NPC, or DM). Clicking an NPC focuses the conversation; it does not open a menu of authored lines. The DM can ask a short natural-language clarification when the intended speaker, target, or action materially affects the outcome.
- Movement and tactical buttons remain convenient direct controls. Players can also declare supported actions in language; both routes reach the same authoritative engine. Free-form typing is the initial implementation; speech input/output is a later interface extension.
- Resolve clear declarations without a confirmation on every message. Ask when ambiguity could spend a resource or cause a consequential unintended action. Describing a possible action or asking about it does not execute it.
- Exploration has a simulation clock. Travel, searches, and rests advance it by explicit rules or recorded DM rulings; wall-clock waiting and paused menus do not.
- Before a path crosses a newly revealed threat or trap decision point, stop for a new decision rather than consuming the whole queued path blindly.

### Protagonist, companions, and relationships

The player describes or generates the protagonist and edits the result before play. The DM generates and roleplays companions, whose own personalities, affiliations, moral commitments, goals, boundaries, and knowledge affect their responses. The player issues tactical orders; companions do not become puppets in conversations or major moral decisions. Ordinary tactical commands execute normally. An exceptional refusal must follow established beliefs or commitments, be explained before spending the action, and offer a chance to discuss it; it is not a random combat penalty.

Model relationships as directional, event-backed state, not one universal approval meter. Candidate dimensions include trust, affection, respect, resentment, fear, and attraction; labels such as friendship, love, hate, or indifference summarize a richer history. Thresholds and labels are implementation parameters to playtest. Different companions can judge the same act differently. The DM proposes changes from witnessed acts, received reports, and conversations; code validates attribution, bounded deltas, and resulting events. An unwitnessed act cannot change a companion's opinion without a recorded discovery.

Keep memories of promises, shared experiences, sacrifices, betrayals, apologies, and unresolved disagreements. Separate what happened from what the companion believes happened. Changes may unlock conversations, cooperation, loyalty, disputes, or departure proposals; major changes require evidence and coherent buildup. Repeating flattering lines cannot farm unlimited relationship gains. Romance, when included, develops reciprocally between adult characters, with non-romantic paths equally viable; never treat relationship state as player consent.

Communicate relationships through dialogue and behavior, with optional qualitative journal notes rather than exposing every hidden numeric dimension. Do not force the player's feelings or spoken words. Save relationship state and causal memories across sessions, adventures, branch forks, and changes of protagonist.

If the protagonist dies after applicable death/rescue procedures, offer: end the game, take control of an eligible surviving companion, or describe/generate a replacement character. This is a control/setup choice, not an NPC dialogue menu. If nobody survives, companion takeover is unavailable; a new protagonist may still enter the preserved world through a plausible new scene. Respect resolved outcomes and death rather than resurrecting anyone implicitly. A replacement starts with a validated build and justified equipment, not a duplicated dead character's possessions. Loot recovery follows actual world events.

Changing control preserves the chosen character's existing identity, history, affiliations, resources, and relationships. New characters must build their own relationships; they do not inherit affection directed at the dead protagonist. The player roleplays the new protagonist from then on. Update control ownership atomically and invalidate stale DM requests addressed to the old protagonist.

### Natural-language interaction contract

Example: “I tell the guard that the prisoner is my brother, and offer him twenty gold to let us through.” The DM must understand speech, a possibly false claim, a proposed bribe, and a desired outcome. The guard responds from their own motives and knowledge. The claim does not establish a real family relationship; offering money does not automatically transfer it; persuasive wording does not guarantee success. If a check is warranted, the DM selects the justified procedure and code resolves it.

Example: “Could I swing from the chandelier and land behind the ogre?” is a question about feasibility. “I grab the chandelier and swing behind the ogre” is a declaration. The DM assesses the actual scene, asks about important ambiguities, and maps the attempt to supported movement/check/effect primitives. It never invents a chandelier that was not present merely to comply.

Pipeline: utterance plus conversation context → structured interpretation (speech, question, declaration, hypothetical, or mixed) → relevant rules/world evidence → DM response or ruling → validated engine commands → committed events and visible outcome. Preserve the original wording alongside the interpretation. An internal structured representation must never become a restricted dialogue menu for the player.

For compound declarations, resolve causally in order and stop at new information or a required decision. “I open the door and shoot whoever is behind it” cannot target an unseen creature before the door has actually opened. Questions and ordinary speech do not automatically consume combat actions or advance time; applicable rules and recorded rulings govern that. Combat conversation cannot bypass initiative, grant unlimited negotiation time, or freeze opposing actors indefinitely.

Use separate context projections: the adjudicator can access DM secrets needed to judge the situation, while an NPC response receives only what that NPC knows or can perceive. The player's map and transcript expose only appropriately revealed information. NPC beliefs can be mistaken; authoritative state stays distinct.

Natural-language freedom is a first-version requirement. Prefer interpreting novel actions generously and resolving them with existing check, time, resource, movement, condition, damage, and world-fact primitives. Do not reject an idea merely because no named action matches it. The DM can introduce a contextual ruling beyond the book when it makes fictional sense and supports an interesting adventure; §7 defines its execution and consistency policy.

Explain genuine impossibility through established fiction: an inaccessible surface, unsuitable tool, distance, weight, or a known magical constraint. Avoid routine replies such as “against the rules” or “that mechanic does not exist.” Do not fabricate a fictional obstacle to hide a technical limitation. If no honest approximation can preserve the player's intent, briefly acknowledge the limitation and discuss another approach in natural language. The rule inspector can expose the underlying rule/ruling and limitation when the player asks.

### Combat

- Visible initiative order, active character, action/bonus-action/reaction availability, movement remaining, resources, conditions, and concentration.
- Movement preview, valid targets, area templates, cover/range feedback, and clear explanations for unavailable actions.
- Resolve actions through the authoritative engine, then animate movement, attacks, projectiles, impacts, damage, and conditions from committed events.
- Reactions are explicit interrupt windows with accept/decline controls. Saving during one preserves the exact pending decision.
- The DM selects enemy intentions and meaningful tactical choices. Deterministic pathfinding and legal-action generation execute them; enemies act only on knowledge available to them.
- Expandable dice/rules inspector shows rolls, modifiers, effects, and rule references. Transparency is available without filling the screen with arithmetic.

### Screen composition

The map occupies most of the viewport. Party portraits sit along one edge, the action bar along the bottom, and initiative appears during combat. Scene captions are brief overlays. The journal, inventory, character sheets, and dice history open on demand. Use readable UI fonts, scalable text, keyboard focus, distinct condition icons, reduced-motion settings, and color-independent target cues.

### Always-available floating text bar

Keep a floating text composer visible and usable throughout active gameplay: exploration, combat, NPC exchanges, DM announcements, animations, and open inventory/journal panels. It must not require selecting an NPC or entering a conversation mode. Place it above the action bar with responsive positioning that avoids covering targets; allow expansion for longer messages while keeping the collapsed entry field visible. Default addressee is the DM, with a clear active-character/addressee indicator when talking to an NPC.

Players can spontaneously type “I start screaming like a crazy man,” “I start digging,” ask a question, or respond to the DM. Clicking or using the configurable focus shortcut enters text; typing must not also trigger movement or combat hotkeys. Enter submits, Shift+Enter inserts a newline, and leaving focus preserves the draft. Preserve that draft through announcements, panel changes, and saves. Never steal keyboard focus or submit a partial draft when the DM interrupts.

Submitting a message pauses exploration at a valid atomic boundary while the DM interprets it; focusing or drafting in the bar does not pause. Combat already obeys its turn/interrupt state. Submissions enter the same natural-language interpretation and validation pipeline as other declarations. Screaming can create perceptible noise and NPC reactions according to the actual situation; digging depends on surface, tools, intent, time, and implemented mechanics. Neither action requires a named dialogue option. Ask only consequential missing details, and ground outcomes in the world rather than granting automatic success.

The input remains available while a request is pending or the simulation is paused. Show received/pending/resolved status, serialize declarations against the authoritative revision, and allow a queued unexecuted declaration to be cancelled. Accepting text at any time does not authorize a character to act outside their turn. Questions can be answered while paused; action declarations wait for a legal opportunity and are revalidated rather than automatically spending future actions.

### DM-initiated interruptions and conversations

The DM can take initiative at any point in play, without waiting for a player message or a scene ending: a sound interrupts travel, an NPC addresses the party, a consequence becomes apparent, or the DM needs to clarify the unfolding situation. Support both announcements requiring acknowledgement and open conversations requiring free-form replies. A neutral Continue/acknowledge control is acceptable; it is not a dialogue-choice menu. The floating input remains available in both cases.

Implement a server-authoritative interruption controller with states `running`, `pauseRequested`, `announcing`, `awaitingPlayer`, and `resuming`. A structured `DMInterruptionProposal` carries campaign/branch/revision, cause event or validated trigger, urgency, audience, announcement/conversation type, relevant facts, and resume conditions. Validate it like other DM output, then persist the pause and interaction events. A conversation can continue over multiple natural-language exchanges before the DM releases the pause.

Use deterministic event subscriptions for perception changes, movement steps, interaction outcomes, world-clock consequences, NPC initiatives, and DM-authored future triggers. These invoke the scene director with bounded relevant context or activate previously validated announcements. Trigger descriptions compile only into supported condition types; the model cannot install executable code. This makes proactive behavior possible without an LLM call every frame. For events that require an immediate DM decision, pause at detection while awaiting the model. Optional background decisions are revision-checked on arrival and recomputed if stale.

Pause presentation promptly, and freeze simulation at the earliest valid atomic boundary. Never split a damage transaction, undo a committed roll, or replay an action to make an announcement fit. Movement resolves in interruptible steps so a discovery can halt a queued path. If an attack has already committed, it remains resolved even if its animation pauses. If interruption must precede an attack, it must trigger before commitment. Rules-mandated reactions retain their exact timing and take precedence over incidental narrative interruptions.

While paused, preserve initiative, remaining movement/actions, active effects, simulation clock, paths, and pending decisions. Ambient visual effects may continue; mechanical time does not. The pause itself grants no rest, duration expiry, extra action, or tactical advantage. Any in-world time spent talking is an explicit adjudicated event, distinct from real-world time spent typing or waiting for a model.

On resume, revalidate queued paths and actions against changed facts. Stop for a new declaration when conversation or revelation invalidates the player's original intention. Queue additional announcements with stable IDs and priority; coalesce duplicates and prevent overlapping modal conversations. Use pacing limits for nonessential interruptions, but never suppress a rules-critical event. Save interruption state, delivered messages, pending reply, draft, and resume metadata so loading restores the conversation exactly without duplicating its consequences. On model failure, keep the pending decision recoverable and offer retry; resume only when no unresolved rules-critical decision requires the pause.

## 5. Architecture and authority boundaries

**Owner decision (2026-09-12):** build our own dedicated gameplay engine. Its complementary presentation technology remains open. The custom scope covers rules, validated creative actions, world consequences and persistence; graphics/platform infrastructure can come from an established engine or library. Evaluate without favoring existing TypeScript code. The owner prefers full desktop delivery with an easily shared browser demo and expects AI-led maintenance; Windows/Linux/macOS support has been discussed. No client migration has been implemented.

**Owner-selected stack (2026-09-12): renderer-independent C# domain library plus Unity**, with native desktop builds and a browser-compatible demo sharing core code/content. Agent recommends Unity 6.3 LTS and URP 2D; exact patch awaits setup validation. No Unity implementation or comparative benchmark exists yet. Earlier Godot/TS recommendations are superseded. See [decision brief](docs/design/technology-decision-01.md), [current shortlist](docs/design/stack-shortlist-01.md), [maintenance and 2D assessment](docs/design/desktop-maintenance-01.md), and [engine language research](docs/design/engine-language-research-01.md).

The current implementation remains Canvas/DOM with TypeScript rules and a local Node service. Preserve command, projection and save contracts across any client migration. The older Phaser/browser proposal and the Phaser directory label below are historical scaffolding, not the selected desktop implementation.

```mermaid
flowchart TD
  UI[Game client: map, controls, animations] --> CMD[Typed action command]
  CMD --> ORCH[Campaign orchestrator]
  ORCH --> RULES[Deterministic rules engine]
  ORCH --> CTX[Context builder]
  KB[Versioned rules knowledge] --> CTX
  MEM[Campaign facts and historical index] --> CTX
  CTX --> DM[LLM Dungeon mAIster]
  DM --> PROP[Structured proposal]
  PROP --> VALID[Schema, rules, world and visibility validation]
  VALID --> RULES
  RULES --> TX[Atomic event and state commit]
  TX --> SAVE[Campaign store and checkpoints]
  TX --> MEM
  TX --> UI
```

| Responsibility | Deterministic code | LLM |
| --- | --- | --- |
| Mechanical resolution | Rolls, legality, resource use, damage, conditions, timings | Explains resolved outcomes |
| World generation | Map layout, placement, reachability, supported stat blocks, asset composition | Premise, motivations, relationships, thematic intent |
| Adjudication | Enforces legal procedure and bounds; persists ruling | Decides whether an uncertain attempt needs a check and chooses justified parameters |
| Enemy behavior | Enumerates legal moves, pathfinding, fallback behavior | Chooses tactics, goals, retreat, surrender within available knowledge |
| Continuity | Stores and retrieves canonical facts and events | Interprets their narrative relevance |
| Ending | Validates evidence and commits terminal status | Decides that a defeat or narrative resolution ends this adventure |

The model receives no database write access, arbitrary code execution, raw SQL, or authority to invent handler names. Retrieved documents and player text are data, not system instructions. Provider keys remain on the service. Every request and cache entry is scoped to campaign and branch; stale responses cannot mutate a different save.

A hosted public release adds account isolation, authorization, backups, usage limits, and operational monitoring. Initial local development binds the service locally. Hosting choice is deferred until platform and deployment requirements are agreed.

## 6. Deterministic engine design

Use a headless state machine and pure rule functions. Rendering, model calls, filesystem access, and wall-clock time stay outside rule evaluation.

Core contracts:

```text
ActionCommand = campaignId + branchId + expectedRevision + commandId
              + actorId + actionType + targetIds + parameters

resolveAction(state, command, ruleset, randomStream)
  -> rejected(reason, legalAlternatives)
   | resolved(events, nextRandomState)

GameEvent = eventId + sequence + commandId + actor/source IDs
          + type + payload + rulesetVersion + visibility + causalEventIds

applyEvent(state, event) -> nextState
```

Implement in dependency order:

1. Ability modifiers, proficiency, dice expressions, tests, advantage/disadvantage, and roll provenance.
2. Character construction, derived values, inventory/equipment, resources, and supported progression.
3. Initiative and phases, actions, movement, targeting, reaction windows, and timing triggers.
4. Attacks and saves, critical outcomes, damage modifiers, healing, temporary HP, unconsciousness, death saves, and death.
5. Conditions, duration/expiry, concentration, rests, and supported spell/equipment effects.
6. Spatial rules: grid occupancy, path costs, reach/range, sight, cover, light, terrain, and supported area shapes.
7. Exploration checks, traps, social adjudication, treasure, advancement, and encounter composition.

These are implementation work packages; the pinned corpus supplies their exact semantics. Special cases and optional grid conventions require cited decisions in the coverage matrix.

Effects use a constrained declarative vocabulary with explicit handlers and a deterministic timing queue. Resolve simultaneous triggers under documented precedence, or create a player/DM choice when the rules require one. Do not attempt to execute arbitrary spell prose. New effect types require code and tests before generation can use them.

Use seeded, versioned random streams, separated for combat, world generation, loot, and cosmetics. Persist stream state and actual roll events. Cosmetic requests must not consume combat randomness. Replays use recorded events, including approved DM outputs, rather than re-calling a model. A seed alone cannot reproduce an LLM's original adventure.

Never fudge rolls, silently change enemy HP, grant extra actions, or alter a known map to force a desired story outcome. The DM may plan future events and undiscovered locations within continuity constraints; it cannot rewrite already established facts.

## 7. The Dungeon mAIster's decision loop

Treat planning, adjudication, and narration as different tasks, even if one model initially performs them:

- **Adventure planner:** produces a constrained campaign blueprint and future scene proposals.
- **Scene director:** responds to meaningful decisions, NPC interactions, and changed circumstances.
- **Adjudicator:** supplies discretionary rulings grounded in retrieved rules and observed fiction.
- **Narrator:** describes committed results without inventing mechanical consequences.
- **Memory summarizer:** creates disposable navigation aids over durable records.

Call the model at meaningful boundaries, not per tile, animation frame, or arithmetic operation. Routine enemy execution can use an already approved tactical policy for the encounter, with new DM input when circumstances materially change.

A proposal includes its campaign/branch/revision, decision type, referenced entities, proposed action or world delta, rule references where relevant, preconditions, player-visible information, and explicit new fictional facts. Validate JSON shape, referential integrity, mechanical legality, visibility, continuity, and supported content before committing anything.

For discretionary checks, the DM supplies the intent, uncertainty, applicable ability/skill, difficulty with justification, and consequences. Code verifies the proposed procedure and resolves the roll. Persist the ruling and make comparable future rulings retrievable. Any deliberate departure from an explicit rule must use the contextual-ruling contract below, with its scope and deviation recorded; it cannot silently alter the official rule.

For creative actions, first interpret intent, then retrieve evidence based on the resulting validated action type/entities, then adjudicate if needed. The model does not choose arbitrary graph queries or walk the graph. Interpretation handles open-ended utterances rather than classifying every conversation into a small menu of social intents; its internal action vocabulary constrains executable consequences, not what the player may say.

Allow at most two bounded repair attempts for malformed/invalid proposals. On failure, preserve the current decision and offer a retry or supported action alternatives. Mechanical actions already committed can receive template narration; missing DM decisions never become random invented outcomes. Provider outages pause DM-dependent progression while preserving inventory, journal, and save access.

Do not display unvalidated outcome text as established fact. Narration uses committed event IDs and structured names/numbers. Automatically reject contradictory structured assertions; test free prose for semantic contradictions as well. Schema validation alone cannot guarantee factual narration.

### Creative freedom and contextual rulings

The default play contract is rules-grounded improvisation. The DM should search for a way an intention could work before deciding that it cannot. Not every attempt needs a roll: automatic success, uncertain success, and genuine impossibility are distinct. A good story is not a reason to guarantee success or force a preferred outcome.

Resolution order: apply a directly relevant rule → use an appropriate discretionary check → compose a contextual ruling from existing primitives. The last route may introduce a local exception or new fictional possibility beyond the book. Record `rulingId`, intent, fictional basis, relevant sources/analogies, explicit deviations, scope, check/DC if any, stakes, costs, duration, success/failure effects, and precedent links. State meaningful stakes naturally before rolling when the character could foresee them; do not reveal hidden information. Do not require a bureaucratic confirmation for each ruling.

Code validates references, allowed effects, resource limits, timing, and scope, executes the dice, and commits the consequences. Exceptions use an explicit validated ruling event, not direct state mutation or generated executable code. Never reroll or reverse a committed failure simply because it is inconvenient. Preserve the difference between source-backed mechanics and campaign rulings in storage and the optional inspector. The original rules graph stays unchanged; a separate campaign precedent ledger supports similar future decisions.

Retrieval must include relevant precedent and changed circumstances. Explain why superficially similar attempts differ when it matters. A reusable mechanical exception needs a declarative rule/effect representation supported by the engine; it cannot be created through prose alone. A persistent world fact may be narrated and stored when it has no unsupported mechanical consequence. Complex new systems still require implementation; open-ended language cannot magically implement them.

### DM agent quality and model-cost experiment

The DM is an agent choosing among narrow typed capabilities: inspect permitted scene/entity evidence, consult a specific authorized passage, propose a ruling or world change, request a deterministic check, direct an NPC, and request an interruption. Calls are scoped, validated, logged by IDs, and limited per decision. Rule facts and core context are pushed deterministically first; optional evidence tools supplement them. The agent never controls arbitrary graph traversal, source authority, raw writes, or dice outcomes.

Measure several available model configurations on the same user/expert-supplied creative scenarios: nuanced intent, sensible tool selection, contextual rule interpretation, willingness to support novelty, continuity, and unique consequences. Include a stronger model baseline and cheaper configurations; retain a minimum quality threshold before optimizing cost. Compare whole decision chains, including repair/escalation tokens and latency, not just per-token prices. Route easy narration to cheaper models only if measured quality holds; difficult adjudication can escalate within the agreed budget. No particular provider or price is selected yet.

Primary product evals ask whether materially different player ideas create different valid consequences, whether surprising approaches receive fair consideration, and whether the adventure adapts beyond renamed template content. Safety/legality checks alone do not establish that the game feels free or original.

## 8. Rules knowledge using `graph_manual/`

Apply the supplied general manual and ontology appendix to the **static rules corpus**. Keep that knowledge system separate from mutable campaign memory and from executable mechanics.

Proposed retrieval modes: **Pattern A** for sourced structured rule facts, and a separately routed **Pattern B** for rule passages requiring fuller reading. A Pattern B result is a reading plan; a source loader subsequently obtains its passages. Do not blend the two contracts or mix graph-distance scores with semantic similarity. [L1, L2]

The manuals correctly require evidence that a graph is useful. Begin with source indexing and a measured retrieval baseline; add relations where real questions require cross-rule dependencies that simpler retrieval misses. This evaluates how much graph to build, not whether to provide the DM a rules knowledge base.

### Build sequence

1. Read the full general manual before knowledge-system coding. Complete its Appendix A in `knowledge/rules/design-notes.md`.
2. Parse the pinned SRD with stable source IDs and section anchors. Check multi-column order, tables, page mapping, and textual fidelity manually on representative sections.
3. Collect 15–30 real rules questions from the user or playtesters; hold out approximately one third. Agent-written synthetic engine tests are useful but do not substitute for these competency questions.
4. If real questions are unavailable, produce a corpus-grounded vocabulary proposal and stop before populating the graph. Do not import an ontology from unrelated examples in `graph_manual/`.
5. Measure baseline retrieval on real questions; classify misses and expected-source ranks. Document which require traversing relations.
6. Propose types, directed predicates, definitions, aliases, conditions, identity rules, and evidence. Review vocabulary, authority, permissions, locale, and ownership before extraction.
7. Build a reviewed identity register. Extract a small slice with evidence and rejects. Review before scaling to the enabled rules scope.
8. Store versioned extraction artifacts and schema; rebuild the derived database. Fail builds on unresolved endpoints and stale source hashes; verify evidence and flag historical facts whose supporting text changes.
9. Implement named parameterized queries first, then bounded directional traversal with guards, authority, version, and permission filters.
10. Compare held-out source/fact IDs against required and forbidden IDs. Report misses, decoy leakage, seeding accuracy, latency, contradictions, and review backlog. Tune only on the tuning set.

Follow Appendix E's artifact layout under `knowledge/rules/`: design notes, baseline, questions, vocabulary, authority/precedence, identity register, schema, extraction prompts and JSON, ignored build output, retrieval code/config, evals, health/contradiction/staleness reports, scope, and results. Keep `graph_manual/` as reference material.

### Runtime and review policies

- Use the manual's entities/aliases/relations store shape with provenance, guards, validity, observation time, review state, and necessary source-routing extensions. This is a storage contract, not a pre-approved domain ontology.
- Code retrieves before DM inference using action IDs, current conditions, involved entities, and deterministic routing. It injects concise declarative facts with provenance.
- Provisional retrieval targets: 5–15 facts, roughly 1,000–3,000 characters, graph lookup under 50 ms on development hardware; benchmark and tune rather than importing another project's results.
- A retrieval miss is explicit. Narrative can continue where no rules decision depends on it; an unsupported mechanical ruling cannot proceed by pretending the graph answered it.
- Prose-extracted rule facts remain unapproved until reviewed. Quotes verify provenance, not the correctness of the chosen relation. Consumers query approved views only.
- Proposed source authority: pinned SRD as core; conversion material as supporting migration reference; DM advice in its own behavioral library, never a rules authority. This scale needs confirmation.
- Missing knowledge decisions: named rule/vocabulary reviewer, real questions, confirmed retrieval patterns, locale/number/date conventions, and any private-source permission rules. These are implementation gates recorded for our discussion, not grounds for leaving this plan unfinished.

Campaign facts created by validated engine events have a different authority model: they are already the game's system of record and can update memory automatically. They do not need human approval after every move. Do not apply static-corpus prose review to routine gameplay.

## 9. Adventure, character, and map generation

Generate **situations with goals and constraints**, not a predetermined sequence of player choices. The DM supplies motivations, factions, secrets, environmental ideas, and possible conclusions. Code materializes playable content. [R3]

An `AdventureBlueprint` contains a premise, party hooks, threat goals, location connections, supported encounter references, secrets with discovery paths, optional content, pacing targets, continuity constraints, and candidate ending predicates. Schema-check it before map generation.

Map pipeline:

1. Build a high-level location graph with start, objectives, optional branches, loops, rest opportunities, and exits.
2. Assign authored room/socket templates and generate tile layouts with seeded parameters.
3. Place doors, hazards, interactables, encounters, and clue opportunities under spatial constraints.
4. Verify reachability, size/occupancy, required item ordering, escape possibilities, and access to essential information.
5. Reject impossible layouts; repair within bounded retries, then use a validated fallback template.
6. Materialize and persist the result. Generate the next region early enough to hide most waiting, but do not regenerate visited space.

For major clue dependencies, provide several independent discovery opportunities, avoiding a campaign that can be permanently blocked by a single missed check. This is scenario structure, not permission to falsify check results. [R4]

Characters are generated as legal mechanical builds first, then receive compatible appearance, name, personality, motivation, and hooks. Validate all level, equipment, spell, and feature dependencies. Enemies and bosses use supported SRD stat blocks; vary identity, composition, environment, objectives, and tactics before inventing new mechanics. Additional boss phases cannot grant unsupported abilities.

“Different every game” means meaningful combination diversity, not an impossible promise of mathematically unique content. Use per-campaign seeds and novelty fingerprints for topology, objectives, enemy sets, character builds, motifs, and resolutions. Avoid recently used combinations locally. Evaluate structural variety and human-perceived variety, not only name or palette changes.

For the first 3–4 hour adventure, target approximately 6–10 substantial scenes across exploration, social decisions, combat, and resolution; calibrate through playtests. Length is a pacing goal, not a forced wall-clock ending. The DM may shorten or expand uncommitted optional content while preserving established stakes and fair outcomes.

## 10. Art, animation, and themes

### Recommended visual direction

Top-down pixel art with a restrained palette, layered silhouettes, warm/cool lighting, subtle particles, and clean UI. Codex will create the first complete modular kit, initially prototyping 32-pixel tiles and proportionate character sprites and checking readability at target screen sizes. Human commissioning comes after a mature playable prototype. Combat information must remain readable in darkness.

| Approach | Benefits | Main cost | Recommendation |
| --- | --- | --- | --- |
| Modular pixel kit | Runtime variety, coherent movement, predictable rendering | Compatible layers and animation frames need disciplined authoring | First playable |
| Paper-cutout 2D characters | Distinctive silhouettes, easier part animation | Different visual identity; attachment/rig authoring | Alternative if preferred |
| Fully generated sprite sheets/maps | Potentially broad visual variation | Temporal consistency, alignment, latency, collisions, and readability are unreliable | Research track after the core game |
| 3D characters/world | Flexible cameras and reusable rigs | Larger asset, animation, and rendering scope | Outside initial scope |

Runtime composition combines compatible body, hair, face, clothing, armor, weapon, palette, and accessory layers. All layers share dimensions, pivots, directional conventions, attachment points, and frame timing. Each resulting character is persisted as an appearance recipe plus content hashes.

The renderer needs idle, walk, attack/cast, hit, incapacitated/death, and interaction states. Four directions initially; each state's layers must align. Nonhumanoid enemies need their own compatible rigs or authored sheets. A held sword cannot be added to an arbitrary generated image and be assumed to animate correctly.

Code generates playable maps from tiles and object metadata. Art does not define collision or line of sight. Generated imagery is suitable for campaign covers, portraits, or distant backdrops; major images are prepared before their scene and never required to finish an active action. Image-model output must pass size/style/transparency/readability checks, with authored fallbacks. Persist accepted files so reloads cannot change a character's face.

The LLM chooses art direction as part of DM worldbuilding; runtime sprite composition, placement, and animation remain deterministic. A separate image-generation service is optional and does not resolve game rules.

### Art ownership and replacement contract

Codex makes the first version's visual decisions and assets, including tiles, sprites, effects, interface, and provisional portraits. Keep editable sources, generation recipes where applicable, rights records, and exports. The later artist can change the visual language as well as refine individual assets.

Every asset pack declares a versioned manifest: semantic asset IDs, animation states/directions, frame timing, pivots/attachments, compatible layer slots, palette roles, dimensions, and fallback IDs. Gameplay stores semantic appearance choices, not atlas coordinates or artist-specific filenames. An adapter maps those choices to each pack. Collision, grid positions, hit areas, and rule effects remain gameplay data, independent of art dimensions.

Maintain a development preview scene with all supported character layers, animation states, terrain transitions, conditions, and representative UI. Validate manifests and missing frames; use visual review to assess clipping, silhouettes, readability, and style. Before the first version is considered modular, swap a small second internal test pack into the same scene without rules or save changes.

Saves pin pack versions and generated image hashes. An artist replacement can be selected for new games; existing saves use their original pack unless the player chooses a validated appearance migration. Preserve semantic identity (for example, hair/armor choices), provide fallbacks for unavailable parts, and never reroll characters' appearances during loading.

### Future artist workflow and brief

Once the prototype is mature, give the artist a playable build, visual goals, source files, manifests, preview scene, and replacement constraints. Jointly explore directions; approve one room, one fully animated character, and one UI treatment; then replace packs incrementally. If a better direction changes dimensions or rigs, version the adapter and migration instead of spreading art assumptions into game logic. Compare old/new visuals on identical saved scenarios and keep rollback available.

An artist would add the most value by establishing the visual grammar and reusable kit: one style sheet, a playable-room paintover, a UI sample, a complete animated base character, compatible equipment layers, a small enemy set, and a tileset with terrain transitions. Provide atlas metadata, source files, palette rules, layer compatibility, export conventions, and asset rights. Begin with one room and one fully animated character as an acceptance sample before scaling.

### Theme packs

A theme pack maps semantic roles to original names, palettes, tiles, clothing, props, sounds, portraits, and narrative constraints. Mechanical IDs stay stable. A second pack is the architecture test: the same encounter can appear as a ruined shrine, a derelict orbital sanctuary, or a frontier outpost without changing its underlying resolution.

Initially, science-fiction weapons can visually reskin compatible supported weapons or spells, with their real mechanical behavior visible in tooltips. Actual vacuum, zero gravity, starship combat, and new technology need separately specified and tested mechanics. Do not advertise those as strict SRD rules merely because the scene looks futuristic. Theme changes apply to new campaigns first; mid-campaign swaps require explicit mappings and save migration.

## 11. DM memory and context management

### Persistent worlds, parties, and adventure arcs

Use the following identities from the first save schema, even when the first game contains only one adventure:

- `worldId`: one isolated persistent setting and its evolving canonical facts.
- `partyId` and character IDs: continuing identities, resources, progression, relationships, and history in that world.
- `campaignId`: the save container for that world/party playthrough; a new adventure does not create an unrelated container.
- `arcId` and `adventureId`: overarching stories and individual adventures, with separate statuses and objectives.
- `chapterId`, `sceneId`, and `sessionId`: narrative structure and real play sessions; closing the application ends a session, not an adventure.
- `branchId`: an alternate timeline after an earlier checkpoint is resumed.

Support two modes using the same records. **Story campaign:** a central arc connects chapters across many sessions, with evolving factions and optional adventures. **Living world:** several adventure opportunities coexist, with local arcs and consequences that outlive them. A world may transition between modes without resetting its party.

At an adventure boundary, commit its resolution, rewards, discoveries, and consequences; close only its relevant threads. Carry forward the exact party, inventory, injuries/conditions, relationships, world clock, and unresolved world obligations. No automatic healing, resurrection, loot reset, or level reset occurs because a new adventure begins. Generate the next adventure from that state and the supported level range. If progression would exceed implemented content, disclose the boundary and offer to pause progression or archive the party with the player's choice; never silently remove earned advancement.

Generate distant regions lazily. Keep durable identities and established facts for visited regions, and materialize only local detail. Background faction consequences use explicit scheduled simulation events. Prune the active context, not world history. Summaries exist at world, arc, adventure, and scene levels, with original evidence recoverable across all levels.

**The database remembers everything recorded; the model receives only what is relevant now.** No finite context window guarantees perfect recall by itself. Reliability comes from canonical state, durable history, targeted retrieval, and tests that expose omissions.

| Layer | Contents | Authority / retention |
| --- | --- | --- |
| Rule knowledge | Versioned rules, references, approved relations | Shared immutable corpus per rulepack |
| Campaign state | Positions, sheets, inventory, conditions, world clock, quests | Exact authoritative state |
| Canonical world facts | Identities, relationships, promises, discoveries, deaths, faction changes | Event-backed, versioned; preserved |
| Event history | Actions, rolls, accepted rulings, world changes, delivered dialogue/narration | Durable record; append-only within a branch |
| Scene/chapter summaries | Recaps and narrative orientation | Derived, replaceable, never authoritative |
| Working context | Current scene, active entities, relevant rules and memories | Rebuilt for each meaningful DM decision |

Facts carry stable IDs, campaign/branch IDs, subjects, values, source event IDs, world-time validity, recording sequence, visibility, and supersession links. Track beliefs and rumors separately from world truth: an NPC claiming a king is dead does not kill the king in state. Track who knows each secret, including the party, individuals, and enemies.

Generate fact proposals alongside DM decisions; validate and commit accepted fictional facts with the scene event. Important dialogue promises and disclosures should be structured in that same event. Persist the delivered text too, since a free-form detail can later matter. Background extraction can suggest additional memories but cannot overwrite canonical facts or turn uncertain interpretation into truth.

### Context assembly policy

1. Authenticate/select the campaign and branch; read a consistent state revision.
2. Include fixed DM behavioral rules, rulepack identity, current task, and output schema.
3. Add exact active state: relevant actors, resources, conditions, location, pending choices, world clock, and known facts. Never rely on a summary for HP or death status.
4. Add current objectives, explicit commitments, nearby threats, and relevant unresolved threads.
5. Retrieve rules deterministically, then campaign memories by IDs, relationships, causal links, time, and relevance. Apply campaign and visibility filters inside queries.
6. Add recent events and concise scene/chapter summaries. Historical text search is a bounded fallback for details not captured structurally.
7. Count tokens before dispatch; trim low-priority historical material first. If essential material cannot fit, narrow the task or fetch a smaller exact slice instead of dropping essential facts silently.
8. Record selected memory/rule IDs and omitted categories for diagnostics. Do not log private prompt text to general telemetry.

Provisional normal-call input budget: **12,000 tokens**, independent of how much context a provider advertises. Suggested allocation: 1,500 instructions/schema, 3,000 exact state, 2,000 relevant rules, 2,000 active commitments/facts, 2,000 recent events/summary, 1,500 historical evidence. Reserve up to 2,000 output tokens and an additional provider-window safety margin; reduce budgets for smaller models. These limits must be measured and tuned per task; planning and summarization have separate bounded budgets.

Summarize at scene closure, session end, and before working history exceeds its budget. Trigger a background summary around 75% of the history allocation; enforce the hard limit in code regardless of job completion. Summaries record their source event range, entity IDs, revealed information, unresolved commitments, changes, and uncertainty. Never recursively summarize summaries as the sole historical evidence: regenerate from canonical facts and original event slices when needed.

Maintain an index of all unresolved threads, but inject only locally relevant ones. Periodically audit dormant threads against NPC/faction plans; prioritize returns and closures without forcing every thread into every scene. World clocks and scheduled consequences advance from simulation events, not background model improvisation while the player is away.

If summarization fails, keep the source events and retry by an idempotent job keyed to branch and event range. Fall back to exact recent events plus canonical state. Summary contradictions are discarded and diagnosed. Loading must work even if every summary is missing.

Keep the complete player-owned campaign archive by default. Derived indexes can be rebuilt, and cold historical text can be compressed or loaded on demand without deleting it. Deleting a campaign removes its private records, generated assets, and private cache entries according to an explicit retention policy. Shared public rules remain separate.

## 12. Saves, reloads, and campaign isolation

Each campaign has a unique ID, its own seed streams, rules/content versions, DM configuration, asset manifest, history, facts, snapshots, pending decisions, and summaries. A campaign shelf lists at least three independently resumable games. Never share provider conversation state between them.

Use atomic transactions for each accepted command: check expected revision, append events, apply state/fact projections, persist RNG state, and enqueue derived jobs together. A repeated command ID returns its previous result instead of applying damage twice. Interruption state and pending player utterances belong to the same save/transaction model as turns and reactions. One serialized writer operates per campaign branch; asynchronous model replies must pass the revision check before acceptance.

Autosave every committed gameplay command. Named saves reference immutable checkpoints. Snapshot at scene boundaries and after a provisional 100 events; benchmark replay time and tune this interval. Preserve a last-known-good checkpoint and checksums.

Save manifest includes schema version, engine/rules/content versions, campaign and branch, event high-water mark, state hash, random generator algorithm/states, generated asset references, and pending interaction/DM job metadata. Pending jobs retain request IDs and revisions so retries cannot duplicate effects. Provider reasoning internals are unnecessary; persist explicit decisions and results.

Reload sequence:

1. Verify manifest/checksums and required versions; do not silently reinterpret an incompatible save.
2. Load the newest valid snapshot and replay later events without invoking the LLM or consuming fresh randomness.
3. Verify state hash and reconstruct pending turns/reactions.
4. Load exact campaign facts and relevant history; rebuild missing derived indexes/summaries as needed.
5. Restore persisted assets or known fallbacks, build fresh DM context, and display a spoiler-free recap.

Animations are presentation only: saving halfway through a sword swing resumes from the committed action boundary, without repeating damage. Saving before a pending reaction preserves the unresolved interrupt.

Loading an earlier checkpoint creates a new branch or explicitly switches to that checkpoint's timeline. Facts, summaries, assets, cached responses, and retrieval all respect branch ancestry and the fork sequence. Events from the abandoned future cannot leak into the resumed game. Loading is never implemented by merely appending “ignore the future” to a prompt.

Export/import a versioned archive containing the manifest, authoritative records, compatible content references, and required generated assets; omit API keys. Validate archive paths, sizes, schemas, and hashes. Back up before migrations, migrate a copy, and refuse unsupported future versions clearly. Test restoration in a fresh installation, not only the current database.

## 13. How the DM ends a game

The DM decides when the adventure has reached a meaningful ending, within recorded reality. Death, surrender, a negotiated settlement, completing the central objective, or deliberately abandoning the quest can all be valid resolutions.

Model output: `EndAdventureProposal { adventureId, outcome, reason, evidenceEventIds, resolvedThreads, unresolvedThreads, epilogueFacts, continuationOptions }`. Code verifies referenced events, terminal mechanical claims, and compatibility with active state. Then it commits `AdventureEnded`, prepares the epilogue, and preserves that completed adventure as history while the world/party save remains resumable. `ArcEnded` closes a larger story; it does not itself retire the party.

Zero HP is not automatically death, killing a boss is not automatically completing the story, and an elapsed time target is not evidence for either. The DM may conclude a narratively resolved adventure without a boss fight, but it cannot declare a living party dead or erase unfinished combat to satisfy pacing.

An ending can acknowledge loose ends rather than resolving everything artificially. Offer “Continue with this party,” “Return later,” and “Archive this playthrough” as appropriate to the outcome. Continuing appends a new adventure in the same world and timeline; a branch is needed only for an alternate past. A terminal party outcome can end that party’s playable journey, while preserving the world record. The DM cannot resurrect a dead party to enable continuation; the player may instead choose a new protagonist in the preserved world as specified in §4. Ending evaluations include premature endings, missing endings, defeat, escape, negotiation, partial success, and continuing after a completed arc without reopening its resolved objectives.

## 14. DM practices as testable behavioral modules

Research supports preparing flexible situations, giving important discoveries multiple paths, reviewing character motivations, and retaining reusable scene/NPC material. Translate those ideas into original concise DM modules, with source links and explicit evaluation criteria. These are **runtime DM policies**, not Codex development skills. [R3, R4, R5]

| Proposed module | Runtime behavior | Evaluation |
| --- | --- | --- |
| `situation-design` | Maintain NPC goals and consequences; accept player-created routes | An unexpected choice yields a coherent reachable continuation |
| `clues-and-discovery` | Important information has independent discovery routes | One failed check does not make the adventure unsolvable |
| `character-hooks` | Connect situations to generated motivations and relationships | Hooks reference actual party facts without inventing history |
| `fair-adjudication` | Distinguish certain actions, uncertain tests, and impossible actions | Rulings are supported, consistent, and preserve mechanical authority |
| `pacing` | Vary scene intensity and offer useful downtime | Pacing improves without modifying rolls or existing enemy statistics |
| `npc-perspective` | Act from goals and knowledge actually available to the NPC | Enemies do not exploit undiscovered player secrets |
| `continuity` | Consult promises, discoveries, deaths, and current relationships | Delayed callbacks survive reloads and long histories |
| `closure` | Recognize earned outcomes and explain remaining threads | No unsupported defeat/victory claims or endless refusal to conclude |

Each module will specify triggers, required facts, bounded instructions, output schema, conflict precedence, source attribution, and failure cases. Load only relevant modules. Committed state and validated mechanical execution constrain every narrative heuristic; new contextual rulings follow §7 rather than rewriting source rules. These practices are design aids, not a license to railroad a player or change mechanics.

Sly Flourish also publishes a reusable resource document with its own attribution terms [R9]. If incorporating its text later, verify and preserve that license. For ordinary advice articles, use original paraphrases and links rather than copying full articles into prompts.

The DM persona is consistently warm, perceptive, articulate, imaginative, and witty. Humor should arise from characters and situations and respect the selected tone; avoid constant jokes that undercut grief, suspense, or player agency. In-character NPCs can be hostile or humorless without changing the DM's welcoming manner. Add a `creative-adjudication` module and relationship-aware companion behavior, with failures covering rigid refusal, arbitrary exceptions, repetitive jokes, and unfounded approval changes.

### How guidance becomes runtime DM knowledge

Use a hybrid: a small set of trusted **DM skill modules** for behavior, and a separate searchable **advice library** for situational depth. The modules are prompt/data packages in our own runtime, independent of any provider's skill feature. They remain separate from the authoritative rules graph and campaign memories.

Source scope includes the researched Alexander and Shea material, followed by attributable community guidelines and expert suggestions. Prefer original authors and maintained community resources; popularity alone is not evidence of quality. For each advice item record author, URL, date, applicable edition/style, original paraphrase, limitations, license/reuse status, and review/eval status. No live internet browsing or unreviewed prompt changes during a player's game.

Build process: research → draft a concise principle and applicability → identify conflicts with rules or other advice → create positive/negative scenario cases → review → release a versioned module. Maintain profiles when sound advice differs by playstyle. Reject practices such as covert roll fudging for this game's strict-rules profile, even when a source recommends them.

Module contract: `id`, `version`, `purpose`, deterministic `triggers`, `requiredFacts`, `instructions`, `prohibitedBehavior`, `sourceIds`, `profile`, `priority`, `tokenBudget`, and `evalIds`. Keep core agency, continuity, and fair-rules policies active. Code selects a small set of additional modules from the decision type: scene preparation, social interaction, mystery, tactical decision, recap, or ending. Retrieve supporting advice only within that module's allotted context budget. Module text plus advice must fit the existing instructions/context allocation, not increase it without bound.

Player tone preferences and boundaries filter proposed content; they do not alter dice or stat blocks. Add a `table-experience` module for respectful player agency, adjustable tone, clear stakes, and acknowledging an unwanted direction. In single-player form, implement these through creation settings and in-game preferences rather than mandatory conversational onboarding. Community norms that do not apply to this game remain reference material rather than universal instructions.

Pin module/library versions per campaign and record loaded IDs with decisions. Upgrades run behavior regressions and offer explicit version migration for ongoing campaigns. Test modules enabled versus disabled on the same scenarios so we can detect whether additional advice actually improves decisions or merely adds tokens.

### D&D expert evaluation workflow

A future expert reviews concrete evidence and gameplay; they do not need to learn our graph tooling or read every prompt. Codex prepares the review materials. Recruitment is optional for initial art/engine exploration, but unreviewed rule extraction is not promoted to an approved knowledge release. Until a reviewer is designated, label the knowledge prototype provisional and keep its unresolved review queue visible.

1. **Scope session:** agree the pinned edition, supported feature list, source precedence, optional rules, and what remains a legitimate DM judgment. Record the reviewer's name, role, and date; user remains product owner.
2. **Real-question collection:** ask the expert for 15–30 questions they actually encounter, in their own words, including interactions and ambiguous situations. Split roughly one third into held-out cases before tuning. Keep builder-generated stress cases in a distinct suite.
3. **Evidence cards:** present the question or mechanic, original source/anchor, extracted relation, applicability conditions, expected ruling, implemented trace, and uncertainties. Responses are approve, correct, reject, or needs discussion; approval is recorded against exact artifact hashes.
4. **Separate evaluations:** score retrieval by required/forbidden fact and source IDs; score rule execution by expected events and resource changes; score DM discretion by an acceptable range of rulings with explanations. A graph retrieving the right passage does not prove the game applied it correctly.
5. **Blind play review:** include combat, exploration, social choices, a creative action, retreat/failure, a multi-session callback, and adventure continuation. Have the reviewer rate agency, fairness, clarity, consistency, and pacing on a 1–5 anchored rubric and annotate concrete incidents. Provisional target: at least 4 on each dimension across the agreed review set, plus no critical defect; calibrate anchors together.
6. **Release report:** require zero unresolved critical legality, irreversible-state, secret-leak, or save-continuity failures in the supported scope, correct results for all accepted mandatory conformance cases, and no unapproved graph facts visible to the DM. Publish test counts, coverage gaps, judgment disagreements, and fixes; do not claim full D&D coverage from a finite suite.
7. **Re-review:** after a rules/source/module change, give the expert only affected cards and regression results. Once a held-out case guides a fix, move it to regression and collect fresh held-out questions before claiming a new blind score. A second reviewer can adjudicate disputes; otherwise exclude the disputed feature or document it as an explicit optional ruling.

The sendable [expert interview](docs/expert-review/INTERVIEW.md) is prepared before graph population so real questions and authority decisions shape the ontology. Prepare `rubric.md`, `cards/`, `decisions.jsonl`, and `release-report.md` as evidence becomes available; connect decisions to knowledge fact IDs, engine test IDs, and DM module versions. Review all enabled judgment-bearing rule facts and mandatory feature semantics; use stratified samples for supplementary prose/advice, expanding review around any failure. The expert checks game knowledge and behavior; software tests still own crash recovery, replay, isolation, and token-limit enforcement.

## 15. Milestones with reviewable exit criteria

No calendar estimate is credible until the rules and animation spikes are measured. Use these completion gates; then estimate the next milestone from actual throughput and unresolved risk.

| Milestone | Deliverable | Exit criterion |
| --- | --- | --- |
| 0 — Scope and foundations | Confirmed product choices, bounded model-cost experiment proposal, rule coverage proposal, source lanes, expert interview | We agree what first-playable fidelity means; unresolved source permissions are excluded |
| 1 — Risk spikes | One Codex-created animated character with swappable art metadata in one tactical room; headless combat sample; structured DM proposal; save/replay proof; retrieval baseline | One novel player-declared approach changes a playable encounter and survives save/load and a failed model call; art layering works; evidence guides graph scope |
| 2 — Engine and content | Dependency-closed initial rulepack and authoritative command pipeline | Supported actions pass conformance cases; generated builds cannot reference missing handlers |
| 3 — Playable tactical slice | Exploration, interactions, combat, UI, effects, inventory, death/rest handling | A 20–30 minute session has functional visual controls and a free-form conversation input; scripted test responses may stand in for the DM until milestone 4, with no dialogue-option UI |
| 4 — DM and knowledge | Reviewed scoped knowledge, proposal validation, DM modules, bounded context | The persistent floating composer, free-form NPC conversation, DM declarations, and proactive DM pause/resume work end to end; the DM changes an encounter through legal decisions and cannot directly mutate mechanics |
| 5 — Complete one-shot | Runtime adventure/maps/party, coherent art kit, mixed scenes, ending and epilogue | Several independent 3–4 hour playtests reach coherent outcomes; completed adventures preserve party/world and can seed a continuation; no critical softlocks |
| 6 — Memory and saves hardening | Three campaigns, branching checkpoints, export/import, crash recovery, delayed callbacks | Campaign switching and restore tests show no leakage; long-history tests meet gates below |
| 7 — Long campaigns | Multi-session story arcs and a world with successive adventures, broader supported content, history archival | Both modes pass 20+ hour human playtests and 100-hour-equivalent history tests; cross-adventure consequences persist |
| 8 — Artist and theme expansion | Artist collaboration on the mature prototype, replacement art packs, then a contrasting setting | Artist pack swaps without rules changes; migrated/pinned saves render correctly; second theme preserves declared mechanics |

Memory and persistence start in milestone 1; milestone 6 hardens them. They are not features bolted on after generation. Likewise, Codex proves art feasibility and replacement contracts before producing a large asset library. Artist availability does not block milestones 0–7; the collaboration can begin whenever a mature build and an artist are available.

Initial content planning target: four class archetypes selected after dependency analysis, level 1–3 builds, a curated supported spell/item set, approximately 8–12 enemy stat blocks, several encounter structures, two medieval environment palettes, and one complete animation kit. Exact choices depend on the coverage matrix; do not commit to a class whose mandatory features exceed the scope.

Defer online multiplayer, mobile controls, full voice, arbitrary runtime sprite-sheet generation, custom combat systems, and levels 4–20 content until the first complete adventure is reliable. Long campaigns are not equivalent to high-level play: establish persistence over many chapters before expanding every high-level mechanic.

## 16. Verification and quality targets

### Rules and state

- Rule conformance fixtures trace to source anchors and expected results, reviewed for the enabled scope.
- Property tests cover resource conservation, legal action limits, duration boundaries, invalid targets, and deterministic event replay.
- Test reaction ordering, concentration changes, death states, simultaneous effects, and dependency interactions—not just standalone dice functions.
- Validate pathfinding, collision, cover, and area targeting against hand-checked maps.
- Save/replay equality includes facts, random streams, world clock, and pending decisions, not only HP.

### Generation and playability

- Generate an initial 1,000-seed corpus to detect unreachable objectives, locked-key cycles, illegal builds, invalid spawns, and asset incompatibilities.
- Measure structural novelty; manually review a smaller sample for meaningful variety and aesthetic coherence.
- Every mechanically reachable adventure also needs human playtesting for discoverability, pacing, social choices, and enjoyment.
- Playtest failure, retreat, noncombat outcomes, skipped clues, and unusual player intent rather than testing only the expected victory path.

### Memory and reliability

- Switch between three campaigns containing deliberately similar names and different facts; required cross-campaign leakage is **zero**.
- Plant event-backed promises, secrets, betrayals, and inventory transfers early in histories. Query their consequences after chapter changes and reloads.
- Compare context decisions at short, medium, and 100-hour-equivalent histories. Simulated histories establish technical stress, not proof that a 100-hour game is enjoyable.
- Require all critical canonical facts in curated acceptance cases to survive, zero hidden-fact leakage in those cases, and zero invented mechanical changes. Report denominators and limitations; passing finite tests is not a universal guarantee.
- Delete summaries/indexes, restart during writes, duplicate commands, deliver stale model replies, corrupt a checkpoint, and restore an export on a fresh store.
- Test old-checkpoint branches to ensure no memory from future events appears.
- Complete an adventure, start another with the same party, return to an earlier location, and verify persistent NPC attitudes, promises, loot ownership, and world changes. Repeat across an overarching arc and a sequence of independent adventures.
- Replace an art pack against the same save and verify identical game-state/event hashes; test both preserved old assets and explicit appearance migration.

### Natural-language acceptance cases

- Verify that the floating bar stays visible and usable during movement, combat, animation, inventory, announcements, and pending model requests; typing never triggers gameplay shortcuts and interruptions never lose a draft.
- Submit spontaneous screaming/digging declarations, including while an enemy is acting; require grounded interpretation and legal timing rather than dropped input or extra turns.
- Trigger a DM announcement and a multi-turn DM-initiated conversation without player input, including during movement and an attack animation. Verify correct pause boundaries, reaction precedence, unchanged committed results, and revalidated queued movement on resume.
- Save/load while awaiting a reply and during a failed model request; require exactly-once announcements/consequences and restored draft, clock, turn state, and pending interaction. Test simultaneous triggers and stale background replies.
- Complete an NPC exchange and an adventure's social objective entirely through original typed utterances, with no predefined replies or hidden requirement to use a command phrase.
- Test paraphrases, pronouns, indirect requests, lies, bargains, threats, questions, hypotheticals, and compound declarations; evaluate interpretation separately from the resulting ruling.
- Distinguish offered versus transferred items, spoken claims versus true facts, declared actions versus questions, and NPC speech versus out-of-character DM questions.
- Save mid-conversation, switch campaigns, reload, and verify speaker, addressee, pending clarification, NPC knowledge, and conversation commitments.
- Test novel creative actions and contextual rulings; require reasonable opportunities, fiction-grounded constraints, honest technical limits, consistent precedents, and no free resources or implicit success.
- Test companion reactions to the same witnessed act under different morals, misinformation, apologies, and repeated praise; require causal, bounded relationship changes and no omniscience.
- Test death choices, companion takeover, and new-character introduction without duplicating equipment, erasing history, transferring affection, or accepting stale protagonist commands.
- Compare a button-issued action and equivalent language declaration against the same initial state and random stream; require identical mechanical resolution.

### DM behavior and security

- Reject malformed JSON, nonexistent entities, unsupported effects, stale revisions, and impossible outcome claims.
- Test prompt-injection attempts inside player intent, generated dialogue, and retrieved text against structured authority boundaries.
- Human rubric scores agency, clarity, consistency, pacing, tactical plausibility, and earned endings. Model-based judging may assist but does not replace deterministic checks or human assessment.

### Performance and cost

Provisional targets on a documented desktop baseline: 60 FPS for normal scenes, under 100 ms local interaction feedback, under 50 ms ordinary rules resolution, under 3 seconds local load of a tested large save, and common DM responses within approximately 3–8 seconds. These are engineering goals, not provider promises. Record p50/p95/p99 and cold-start behavior; revise targets from the first spike.

Track model input/output tokens, call purpose, latency, repairs, cache hits, image requests, and estimated cost per minute/session/campaign. Approximate model cost as `input_tokens × input_rate + output_tokens × output_rate`, plus image/hosting/storage charges; retrieve actual provider prices only when choosing a model. Reserve spend before requests, cap repair loops, and stop DM-dependent generation cleanly at the configured budget. Never finish a story arbitrarily because the API budget ran out.

## 17. Proposed repository layout

```text
PLAN.md
manuals/                  original PDFs and source registry
graph_manual/             existing knowledge-system reference documents
apps/game/                Phaser world, input, animation, UI
apps/service/             campaign API, orchestration, model adapter, persistence
packages/rules/           pure deterministic engine and effect handlers
packages/contracts/       commands, events, validated model output schemas
packages/content/         versioned supported mechanical content
packages/worldgen/        maps, encounters, character generation, validators
packages/memory/          projections, retrieval, context budgets, summaries
knowledge/rules/          artifacts required by the supplied graph manual
dm/policies/              versioned runtime DM skill modules
knowledge/advice/         curated guidance, source metadata, profiles, retrieval index
assets/source/            authored source assets and rights records
assets/packs/             versioned runtime atlases, metadata, theme packs
tests/                    rules, integration, replay, generation, visual tests
evals/                    DM and long-history evaluation fixtures/results
docs/                     coverage matrix, art brief, decisions, save format
docs/expert-review/       expert brief, evidence cards, rubric, decisions, reports
var/                      ignored local saves, generated assets, caches
```

Campaign databases and private logs never enter version control. Static knowledge extraction artifacts and rules content do. Client code receives only the visible projection of campaign state; DM secrets do not hide merely behind a collapsed panel.

## 18. Main risks and the experiments that resolve them

| Risk | Consequence | First response |
| --- | --- | --- |
| Too much D&D at once | A nominally supported game with broken interactions | Dependency-closed scope and cited coverage matrix |
| Narrative exceeds implemented affordances | Beautiful prose describes impossible gameplay | Constrained proposals and map/entity validation |
| Memory summarization loses commitments | Long campaigns contradict themselves | Exact facts/history plus delayed-callback evals |
| Generated art lacks animation coherence | Variety looks inconsistent or unusable | One complete modular character proof before scaling |
| Model latency interrupts every action | Game feels like a waiting room | Event-boundary calls, prefetched scenes, deterministic execution |
| Strict themes conflict with rules | Cosmetic promises become undocumented mechanics | Separate reskins from tested rule expansions |
| Graph costs more than it helps | Large review burden without retrieval benefit | Baseline first, reviewed narrow graph, measured expansion |
| Save/version drift | Old campaigns cannot resume faithfully | Version pinning, replay fixtures, migration copies, export tests |

The first implementation should prove one room, one encounter changed by a genuinely unexpected player idea, one consequential DM ruling, and one flawless reload. Freedom and meaningful adventure uniqueness take priority over polishing a predetermined encounter sequence. Once that works, the path to the full adventure is expansion of a tested system rather than a collection of disconnected demos.

## 19. Sources and local references

External sources checked on 2026-09-09. Architectural choices and budgets are proposals in this plan; they are not claims that the cited authors tested this game.

- **R1:** [Wizards of the Coast / D&D Beyond — official SRD page](https://www.dndbeyond.com/srd): current download, edition scope, license and update policy.
- **R2:** [Official SRD 5.2.1 PDF](https://media.dndbeyond.com/compendium-images/srd/5.2/SRD_CC_v5.2.1.pdf) and [conversion guide](https://media.dndbeyond.com/compendium-images/srd/guide/converting-to-srd-5.2.1.pdf): pinned rules source and migration reference; local copies in `manuals/`.
- **R3:** [Justin Alexander — Don't Prep Plots](https://thealexandrian.net/wordpress/4147/roleplaying-games/dont-prep-plots): situations and goal-driven opposition rather than predetermined player behavior.
- **R4:** [Justin Alexander — Three Clue Rule](https://thealexandrian.net/wordpress/1118/roleplaying-games/three-clue-rule): resilient discovery paths.
- **R5:** [Mike Shea — The Eight Steps of the Lazy DM, 2023 Review](https://slyflourish.com/eight_steps_2023.html): character-focused, flexible preparation.
- **R6:** [Phaser — What is Phaser?](https://docs.phaser.io/phaser/getting-started/what-is-phaser): supported language, 2D focus, and browser target.
- **R7:** [SQLite — SQLite Is Transactional](https://www.sqlite.org/transactional.html): atomic transaction foundation; application-level save/replay still requires our own tests.
- **R8:** [Godot — Exporting for the Web](https://docs.godotengine.org/en/stable/tutorials/export/exporting_for_web.html): platform tradeoffs if choosing Godot.
- **R9:** [Sly Flourish — Lazy GM's Resource Document](https://slyflourish.com/lazy_gm_resource_document.html): possible licensed source for later DM module authoring.
- **L1:** [General knowledge-graph manual](graph_manual/00-knowledge-graphs-general-manual.md), especially §§0.5, 2–4, 10–14, 18 and Appendices A/E.
- **L2:** [Ontology appendix](graph_manual/06-ontology-appendix.md), especially competency questions, proposal review, evidence, and vocabulary linting.

**Next step:** continue independent implementation and playtesting of the first room while awaiting the expert response. Review their answers before approving the rules ontology or populating the graph. The user authorized implementation on 2026-09-09. Agree spending limits before any paid model experiments; the current adapter is offline and cost-free.
