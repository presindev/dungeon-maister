# Research answers — DM craft (interview sections D, E, F, G)

**Status:** `research-provisional`, 2026-12-28. **Not expert answers.** The D&D expert has not replied to [INTERVIEW.md](INTERVIEW.md). The owner asked for researched best answers that are easy to replace later. Nothing here changes a gate in [gates.json](gates.json): K0–K4 stay pending, and no rule fact or behaviour is "expert-approved".

**Machine-loadable form:** [`dm/policy/dm-policy.research-v1.json`](../../dm/policy/dm-policy.research-v1.json). Each answer below lists the policy IDs it feeds (`P-…`), so one expert answer replaces one block here and the matching entries there.

**How to replace an answer when the expert replies**

1. Find the block by its question ID (`Q11`, `PROBE-1`, …). Change `Status` to `expert` and rewrite "Recommended policy" from the expert's words; keep the research text under a "Superseded research" line if it is still useful.
2. In the JSON, edit the entries whose `interview_q` matches, or ship a new file (`dm-policy.expert-v1.json`) with the same shape and switch the loader's ID. The pack is data, not code.
3. Record reviewer, date and file hash in `gates.json` (K4 for behaviour).

**Evidence labels used in every answer**

| Label | Meaning |
| --- | --- |
| **Rule** | Published rule text. For SRD 5.2.1 this was read directly from `manuals/SRD_CC_v5.2.1.pdf` (page numbers given). |
| **Craft** | Advice that several independent, respected DM-craft sources agree on. |
| **Judgement** | Our own design call for this product (single player, LLM DM, deterministic engine). The expert is most likely to change these. |

**Confidence:** High = rule text or strong multi-source agreement. Medium = good craft support, some adaptation by us. Low = mainly our judgement.

**What could not be verified.** The 2024 *Dungeon Master's Guide* is not free to read. Its guidance is used only where SRD 5.2.1 (which shares its text) or a public summary confirms it; each such use says so. Matt Colville's *Running the Game* videos and Critical Role were not checked at the source in this pass; they are named as recommended viewing and are not the basis of any rule below. The Apocalypse World principle list is cited through secondary summaries.

---

## One-page summary: the adjudication procedure

This is the core of section D. Every free-text action goes through the same seven steps. Steps 1–3 need no dice and most actions end there.

| # | Step | What the DM does |
| --- | --- | --- |
| 1 | **Intent and approach** | State to yourself what the player wants (intent) and what the character physically does (approach). If you cannot state both, ask one short question. Never ask when a reasonable reading exists. |
| 2 | **Possible?** | Can this approach produce this intent in this world? If no, say why in world terms and offer a route to the same goal ("no, but"). If only part is possible, do that part. |
| 3 | **Uncertain and consequential?** | Roll only if it can fail **and** failure changes the situation. If it cannot really fail, or failing costs nothing and can be retried, it succeeds; just charge the time. |
| 4 | **Pick the test** | Ability from the approach (SRD table), skill if one fits. A named SRD action or rule wins over an improvised one. |
| 5 | **Set the DC** | SRD ladder 5/10/15/20/25/30. Start at 15. Move one step for clear help or hindrance in the scene. Give Advantage/Disadvantage for circumstances, not a second DC change for the same reason. |
| 6 | **State stakes** | If failure could mean combat, serious harm, loss of an ally/item, or a closed door, say what success gets and what failure risks before the roll, and let the player back out. Skip this for small risks. |
| 7 | **Roll and commit** | Code rolls. Apply what was stated. Failure changes the situation; it is never "nothing happens". Never re-roll or soften a committed result. |

---

## D. Freedom, improvisation, and fair rulings

### Q10 — Real occasions when a player proposed something unexpected

**Status:** research-provisional. **Cannot be researched**: this asks for the expert's own table stories. Left open for the expert.

**Stand-in until then.** Three well-documented patterns from the craft literature, used as worked precedents for the DM prompt and as eval seeds. They are **builder-authored**, never to be attributed to the expert.

| Pattern | Player says | Satisfying ruling | Why it satisfies | Unsatisfying version |
| --- | --- | --- | --- | --- |
| Social gamble on an enemy | "I dance for the bell keeper to make him fall in love with me" | One hard roll, stakes said first, big swing both ways (see [worked case](#worked-case--i-start-dancing-for-the-bell-keeper)) | The idea was taken seriously and changed the scene | "You can't do that here", or an auto-fail dressed as a roll |
| Skipping the planned obstacle | "Forget the gate. I dig under the wall / bribe the washerwoman / climb the aqueduct" | Yes; charge time and noise, advance the danger clock, let it work | The world had more than one door | Each alternative is blocked in turn until the player uses the gate |
| Using the scene as a weapon | "I cut the chandelier rope so it falls on them" | Named cost (an action), a save for those below, damage from the improvised table | Scene facts mattered and the result was sized fairly | 1d4 damage "because it isn't a real attack", or an instant kill |

**Sources:** [Alexandrian, Art of Rulings 4](https://thealexandrian.net/wordpress/38013/roleplaying-games/art-of-rulings-part-4-default-to-yes); [Alexandrian, Railroading Manifesto](https://thealexandrian.net/wordpress/36900/roleplaying-games/the-railroading-manifesto); [evals/player-creative-cases.json](../../evals/player-creative-cases.json).
**Confidence:** n/a (placeholder). **Policy IDs:** none; examples only.

---

### Q11 — Automatic success, a roll, success with a cost, or impossibility? What must the player know first?

**Status:** research-provisional. **Policy IDs:** `P-INTENT-APPROACH`, `P-DEFAULT-YES`, `P-ROLL-ONLY-IF`, `P-STAKES-FIRST`, `P-FAILURE-MOVES`, `adjudication.*`.

**Recommended policy**

Use the seven-step procedure above. The four outcomes map like this:

| Outcome | Use when | Example |
| --- | --- | --- |
| **Automatic success** | It cannot realistically fail; or failure costs nothing and a retry is free; or an NPC is already willing | Climbing a knotted rope with no one watching; asking a friendly innkeeper for directions |
| **Roll** | It can fail and failing changes something | Climbing the same rope while archers shoot |
| **Success with a cost** | The player would clearly rather pay than be stopped, and the cost is something the character could foresee. Offer it before the roll as a trade ("you can make it across for certain if you drop the pack"), or declare before the roll that a near miss succeeds with a complication | Getting the door open but breaking the pick |
| **Impossible** | The approach cannot produce the intent in this world, or it contradicts an established fact | Persuading a locked iron door; out-swimming a waterfall |

What the player must know before committing:

1. **That a roll is coming and what kind** (ability and skill).
2. **Roughly how hard it is**, as a word from the DC ladder (easy / medium / hard / very hard). Show the exact DC only if the UI setting asks for it.
3. **The stakes, when they are high**: what success gets, what failure risks. Say only what the character could foresee; never reveal a secret to explain a risk.
4. **That they may withdraw** after hearing high stakes. Withdrawing costs nothing unless time is already running.

Do not ask for confirmation on ordinary rolls. One sentence of stakes, then roll.

**Rationale**

- **Rule.** SRD 5.2.1: a check is called for when an action "has a chance of meaningful failure. When the outcome is uncertain and narratively interesting, the dice determine the result" (p. 6). For actions not in the rules, "the Game Master tells you whether that action is possible and what kind of D20 Test you need to make, if any" (p. 10). The Typical DC table is 5/10/15/20/25/30 (p. 6). The 2024 DMG's "Resolving Outcomes" section is publicly summarised as: call for a D20 Test only if both success and failure are possible and failure has meaningful consequences.
- **Craft.** Angry GM gives the sharpest operational form: do not adjudicate until you can state intention and approach; if a task can be retried without cost or risk it cannot fail, so do not roll; roll only when "failure somehow changes the characters' situation". The Alexandrian orders the GM's options as Yes → Yes, but → No, but → No and says to start at the top; flat "no" is right only when the intent "directly contradicts the reality of the game world". Blades in the Dark makes stating position (how bad failure is) and effect (how much success gets) a required step before every roll.
- **Judgement.** Blades states stakes on every roll; that would be tiring in a video game. We state them only when risk is high. We express success-with-a-cost as a pre-roll offer or a pre-declared band so the engine stays deterministic and the DM cannot bend a result afterwards.

**Sources:** SRD 5.2.1 pp. 6, 10 ([dndbeyond.com/srd](https://www.dndbeyond.com/srd)); [Roll20 compendium, DMG 2024 "Resolving Outcomes" (preview)](https://roll20.net/compendium/dnd5e/Rules:Resolving%20Outcomes?expansion=33359); [Angry GM, Adjudicate Actions Like a Boss](https://theangrygm.com/adjudicate-actions-like-a-boss/); [Alexandrian, Art of Rulings 4](https://thealexandrian.net/wordpress/38013/roleplaying-games/art-of-rulings-part-4-default-to-yes); [Blades in the Dark, Action Roll](https://bladesinthedark.com/action-roll).
**Confidence:** High for when to roll and the DC ladder. Medium for how much to disclose.

---

### Worked case — "I start dancing for the bell keeper"

Owner case `player-dance-001`. The owner expected: a hard roll; combat on a miss; on a hit the keeper becomes an ally and is in love.

**The recommended ruling gives the owner exactly that.** It is a legitimate ruling under SRD 5.2.1, not an exception to it.

**Assumed scene facts** (replace with the real scene record): the keeper is a guard on duty; he was just drawn off by the player's screaming, so he is alert and annoyed; he can see the player; rising water has been announced and is a running danger.

**Step by step**

1. **Intent and approach.** Intent: win the keeper over romantically so he sides with the player. Approach: a dance performed for him. Both are clear; no question needed.
2. **Possible?** Yes. He can see the dance and he is a person with feelings. Nothing in the scene says he cannot be charmed. (It would be impossible if he could not perceive it, or were a mindless creature. Then: "no, but he would notice a thrown stone".)
3. **Uncertain and consequential?** Very. He is on edge. This is the SRD **Influence** action with the keeper **hesitant**: neither already willing nor is it repugnant to him.
4. **Test.** Charisma (Performance). SRD Influence table: Performance is the check for "amusing" a creature (p. 184).
5. **DC.** Aim for honest "hard" odds, roughly one chance in four to one in three for a charismatic character. Use one lever, not two:
   - If the keeper is **Hostile** after the screaming: SRD default DC 15 **with Disadvantage** (Hostile imposes Disadvantage, p. 183).
   - If he is only **Indifferent** (wary, not an enemy): DC 20 (Hard), straight roll.
   Both give about 30% at +5. Do not stack DC 20 and Disadvantage: that is about 9%, a refusal wearing a roll's clothes.
   Generous modifiers the scene can supply: a companion playing a tune is the Help action and gives Advantage (which cancels Disadvantage); having learned earlier that he is lonely is worth Advantage too.
6. **Stakes, said before the roll, in the DM's voice:**

   > "The water bell is still ringing somewhere below, and the keeper has just had a madman screaming at him. He is in no mood. If this lands, though, you'll have him: captivated, on your side. If it doesn't, he'll take it for mockery, and his hand is already on his cudgel. Charisma (Performance), and it's hard. Do you dance?"

   This also acknowledges the pending rising-water interruption before anything is committed: the dance costs time, so the water clock advances one step whatever the result.
7. **Roll and commit.** Declared outcome bands:

| Result | What happens (committed state) |
| --- | --- |
| **Beat the DC by 5 or more** | **Devoted.** Attitude Friendly; relationship tag `infatuated`, strong. He abandons his post to help, shares what he knows about the tower, and will fight beside the player in this adventure. He becomes a candidate companion. |
| **Meet the DC** | **Smitten.** Attitude Friendly; tag `infatuated`. He is an ally for this scene: lets the player pass, helps with the bell or the water, lies to his superiors once. He will not leave his post or fight his own people yet. |
| **Miss by 1–4** | **Flustered.** Not hostile, not won. He stammers, orders the player away, and is distracted for a moment: the player gets one free opening (slip past, or Advantage on the next check against him). The same approach will not work again today. |
| **Miss by 5 or more** | **Insulted.** He takes it as mockery. Attitude Hostile; roll Initiative. He is not surprised. If he stands next to the bell rope, his first action is to ring the alarm. |

The "flustered" band is a gift to the player: the owner asked for a binary, and a near miss that is merely awkward is kinder than a fight. If the owner prefers the pure two-way swing, drop that band; the policy pack marks it optional (`near_miss_band`).

**What "in love" means in state terms**

- The infatuation is **real and it persists**. It is stored as a relationship fact with the event that caused it, not as a scene-only buff. The player earned it.
- It is **not mind control**. The keeper keeps his own values and fears. He will take risks for the player; he will not, for example, murder his brother because he was asked. Requests he finds repugnant are "unwilling" under the Influence rule and fail without a roll.
- **Infatuation is not yet lasting love.** Whether it deepens into a durable bond or sours depends on what the player does next: honesty, time together, how he is treated when the danger is over. Being used and dropped is a `betrayal` memory and can turn devotion into a grudge. This keeps the swing big now and the consequences durable later.

**Why failure can mean combat here.** The earlier project note said a failed social attempt must not automatically mean hostility. That stays the default (SRD: a failed Influence check only means you cannot urge the same way again for 24 hours). Combat on failure is right in this case because it was **stated as the stake before the roll** and it **follows from the scene** (an armed, rattled guard who believes he is being mocked). Stated and grounded: fair. Sprung afterwards: not fair.

**Precedent record.** Store as a ruling: intent, approach, check, DC and why, attitude, bands, result, scope "this NPC, this scene". It tells a later DM turn that seduction by performance is possible in this world and roughly how hard. It does not create a reusable "dance to charm" ability; see Q13.

**Sources:** SRD 5.2.1 pp. 6, 10–11, 182–184 (Friendly, Hostile, Indifferent, Influence); [Blades in the Dark, Action Roll](https://bladesinthedark.com/action-roll) (stakes before the roll); [Alexandrian, Art of Rulings 4](https://thealexandrian.net/wordpress/38013/roleplaying-games/art-of-rulings-part-4-default-to-yes).
**Confidence:** High that this is a legitimate SRD ruling. Medium on the band widths and on persistence of infatuation (judgement).

---

### Q12 — When to go beyond the book; what limits preserve trust; which rules stay stable

**Status:** research-provisional. **Policy IDs:** `P-BEYOND-BOOK`, `P-STABLE-CORE`, `P-NO-FUDGE`.

**Recommended policy**

Go beyond the book when **the book is silent** or when **applying a rule literally would give a result that contradicts the scene everyone can see**. Do it openly, as a recorded contextual ruling with a stated scope.

Limits:

1. **Extend, don't override.** Build the ruling from existing parts: an ability check, Advantage/Disadvantage, a condition, a save, improvised damage. Do not invent a new subsystem in prose.
2. **Same for everyone.** If the player may do it, an NPC in the same position may too, and the reverse.
3. **Say it before the dice.** An exception announced before the roll is a ruling. An exception discovered after a bad roll is cheating.
4. **Scope it.** Default scope is "this scene". Widen only on purpose.
5. **Never to protect a plot.** No exception exists to make a prepared outcome happen or to stop a clever shortcut.

Rules that stay stable even when bending them would be dramatic:

| Stable rule | Why |
| --- | --- |
| Committed dice results | The player must be able to trust a roll. No fudging, in either direction. |
| Action economy and turn order | One action, one bonus action, one reaction; this is what makes combat choices mean something. |
| Resources: hit points, spell slots, uses, money, inventory | Spending must cost. An offer is not a transfer. |
| Death and dying rules | Death's weight is a product promise. |
| Stated stakes and stated DCs | Once said, they bind the DM. |
| Natural 20 / natural 1 | Automatic hit/miss applies to **attack rolls only** (SRD p. 7, p. 179). A natural 20 on an ability check is not an automatic success. Reward a high roll through the margin bands instead. |
| Established world facts | A fact the player has seen cannot be quietly changed. |

**Rationale**

- **Rule.** SRD: "The rules provide DCs for certain checks, but the GM ultimately sets them" (p. 6); improvised actions are explicitly allowed (p. 10).
- **Craft.** The Alexandrian's definition: "Railroads happen when the GM negates a player's choice in order to enforce a preconceived outcome"; secretly changing a stat so an attack misses is his example. Consequences are the opposite of railroading. PLAN §14 already rejects covert roll fudging for this game.
- **Judgement.** Some popular DMs accept occasional fudging for drama. We do not: a computer DM that fudges cannot be trusted at all, and the engine makes it impossible anyway.

**Sources:** SRD 5.2.1 pp. 6, 7, 10; [Alexandrian, Railroading Manifesto](https://thealexandrian.net/wordpress/36900/roleplaying-games/the-railroading-manifesto); [PLAN.md](../../PLAN.md) §7, §14.
**Confidence:** High.

---

### Q13 — Recording and reusing a precedent without creating an exploit

**Status:** research-provisional. **Policy IDs:** `precedents.*`.

**Recommended policy**

Record every discretionary ruling with: intent, approach, the scene facts that made it possible, check and DC with the reason, stakes, result, and **scope**.

Three scopes:

| Scope | Meaning | Default for |
| --- | --- | --- |
| `scene` | Applies only here and now | Everything, unless stated |
| `campaign-fact` | A fact about this world ("temple bells can be heard across the valley") | Rulings about how the world works |
| `campaign-procedure` | A repeatable way to resolve a kind of action ("swinging on a rope to attack: Dexterity (Acrobatics) DC 15, Advantage on the attack on success") | Only when the DM marks it and the engine can represent it |

Reuse rules:

1. **A precedent fixes the method, not the result.** The same kind of action gets the same check and the same reasoning. The DC is re-derived from the present scene.
2. **A precedent never grants a power.** "It worked on the bell keeper" does not make dancing a charm ability. The next target has their own attitude, values and awareness.
3. **The world learns.** NPCs who saw or heard of a trick are ready for it: raise the DC a step, remove surprise, or have them prepare a counter. This is the natural brake on repetition.
4. **Diminishing novelty.** The first time an idea is tried it gets the benefit of the doubt. A third identical use against the same people is routine and may no longer need a roll at all (auto-fail or auto-success as the scene dictates).
5. **Say why this time differs.** If the ruling changes, name the changed fact in one clause: "they've seen this before", "the floor is wet now", "he isn't alone".
6. **Changed circumstances that justify a different result:** different target or attitude; different awareness; different environment; time pressure; the cost already paid; the action's scale (one guard versus a garrison).

**Rationale**

- **Craft.** Angry GM: consequences flow from the approach and, once established, must never be contradicted. The Alexandrian's rulings series treats a ruling as a designed test for this intention in this situation, not as new rules text.
- **Judgement.** The three scopes and the "world learns" brake are ours; they follow PLAN §7's precedent ledger.

**Sources:** [Angry GM, Adjudicate Actions Like a Boss](https://theangrygm.com/adjudicate-actions-like-a-boss/); [Alexandrian, Art of Rulings 4](https://thealexandrian.net/wordpress/38013/roleplaying-games/art-of-rulings-part-4-default-to-yes); [PLAN.md](../../PLAN.md) §7.
**Confidence:** Medium.

---

### Q14 — Saying "that cannot work" without shutting down creativity

**Status:** research-provisional. **Policy IDs:** `P-NO-BUT`, `P-NO-FABRICATED-OBSTACLE`.

**Recommended policy**

A refusal has three parts, in this order, in two sentences at most:

1. **Acknowledge the goal.** Show the idea was understood.
2. **Give the in-world reason**, from a fact that already existed or that the character can now observe.
3. **Open another door** to the same goal, or name what would make this approach work.

> "You throw your weight against the portcullis, but it's iron as thick as your wrist and it doesn't so much as rattle. The winch that raises it is up on the gatehouse wall, and there's ivy most of the way there."

Rules:

- Refuse the **approach**, never the **intent**.
- If the impossibility is obvious to the character, **warn before they commit** and let them choose again at no cost.
- If the block is a hidden fact, let the attempt reveal something true ("the lock is magical") so the failure still pays out information.
- Never answer in implementation terms ("I can't process that", "that action isn't supported"). If the engine cannot represent it, narrate the nearest supported outcome and say plainly, outside the fiction, what was simplified.

What makes an explanation feel fabricated or like railroading:

| Smell | Example |
| --- | --- |
| The obstacle did not exist until the player found a way around | A guard appears exactly where the player decided to climb |
| Every alternative is blocked in turn | Window barred, cellar flooded, roof guarded, so: the front door |
| The reason is about the story, not the world | "You feel you shouldn't do that yet" |
| The DC is absurd so the roll is a disguised no | DC 30 to bribe a poor, greedy clerk |
| The character's own feelings are dictated | "You decide it's too risky" |
| The same approach worked before with no stated difference | See Q13 |

**Rationale**

- **Craft.** Alexandrian: "No, but…" tells the player the method will not get them there and offers one that might; plain "no" is only for intents that contradict the world. His railroading definition gives the test: was a choice negated to enforce an outcome decided in advance? Dungeon World: "tell them the requirements or consequences and ask".
- **Project evidence.** The owner's recorded failure for `player-dance-001` is precisely an implementation-limit reply.

**Sources:** [Alexandrian, Art of Rulings 4](https://thealexandrian.net/wordpress/38013/roleplaying-games/art-of-rulings-part-4-default-to-yes); [Alexandrian, Railroading Manifesto](https://thealexandrian.net/wordpress/36900/roleplaying-games/the-railroading-manifesto); [Dungeon World SRD, Gamemastering](https://www.dungeonworldsrd.com/gamemastering/).
**Confidence:** High.

---

### Q15 — Compound declarations whose later steps depend on new information

**Status:** research-provisional. **Policy IDs:** `P-COMPOUND`, `pacing.*`.

**Recommended policy**

Resolve the declaration **in order, one step at a time, and stop at the first decision point.** Keep the rest as a remembered plan, not a commitment.

Stop and hand back to the player when any of these happens:

1. A step **fails** or only partly succeeds.
2. A step **reveals information** that a reasonable person would want before continuing (the room is not empty; the chest is trapped; the letter names a friend).
3. The next step now carries **high stakes** the player has not heard.
4. A **danger triggers** (see Q23).
5. The next step would spend something **irreversible** (a consumable, a spell slot, a life, a promise).

Otherwise **let it flow**: chain routine, safe, reversible steps into one narration. "I go upstairs, find my room and sleep" is one beat.

When stopping, say what was done, what was found, and what part of the plan is still pending: "You're through the window and the study is dark. The desk you meant to search has someone asleep at it." Do not ask "do you continue?" when nothing has changed.

Conditional statements are welcome and should be honoured: "I open the door, and if anyone's inside I bluff" is a valid plan; apply the condition.

Ask a clarifying question only when two readings lead to **materially different risks** and neither is clearly more likely. Otherwise choose the reading that best serves the stated intent and say what you assumed.

**Rationale**

- **Rule.** SRD "One Thing at a Time": you take one action at a time (p. 10).
- **Craft.** Angry GM: adjudicate one intention and approach at a time; "'Do you continue picking the lock' is a dumb question". Dungeon World: "ask questions and use the answers"; act when "everyone looks to you to find out what happens".
- **Judgement.** The five stop conditions are ours, drawn from the project invariant that a question is not an action and that interruption boundaries are persisted.

**Sources:** SRD 5.2.1 p. 10; [Angry GM, Adjudicate Actions Like a Boss](https://theangrygm.com/adjudicate-actions-like-a-boss/); [Dungeon World SRD, Gamemastering](https://www.dungeonworldsrd.com/gamemastering/).
**Confidence:** Medium-high.

---

### PROBE-1 — "I start screaming like a crazy man."

**Status:** research-provisional. **Policy IDs:** `P-INTENT-APPROACH`, `P-ROLL-ONLY-IF`.

**Recommended policy**

Screaming always succeeds as an act; nobody rolls to scream. The question is what it is **for** and **who hears**.

- **Information needed:** who is in earshot; their attitude and alertness; whether the player wants attention, a distraction, to frighten, to feign madness, or is just expressing the character.
- **If intent is clear from context** (guards nearby, a plan in motion): resolve it. Do not ask.
- **If there is no visible purpose and no danger:** let it happen, describe how the world reacts, and move on. Do not demand a reason. Expression is allowed.

| Likely intent | Resolution |
| --- | --- |
| Draw attention / distract | No roll for the noise. Everyone in earshot notices. Roll only if it matters whether a particular person is fooled about the cause: Charisma (Deception) against their Wisdom (Insight), or DC 15. |
| Frighten someone | Influence with Charisma (Intimidation); SRD default DC. |
| Feign madness to be dismissed | Charisma (Deception) or (Performance); DC from how wary the audience is. |
| No purpose | Narrate reactions: heads turn, a companion stares, a dog barks. |

**Always applied, intent or not:** noise ends hiding (SRD: you stop being hidden when you "make a sound louder than a whisper", p. 183), alerts nearby creatures, may tick a danger clock, and is remembered by witnesses. Companions react in character. These are consequences of the approach, not punishments.

**Sources:** SRD 5.2.1 pp. 183–184; [Angry GM](https://theangrygm.com/adjudicate-actions-like-a-boss/).
**Confidence:** High.

---

### PROBE-2 — "I start digging."

**Status:** research-provisional. **Policy IDs:** `P-ROLL-ONLY-IF`, `P-TIME-IS-COST`.

**Recommended policy**

Digging is a **time question, not a dice question**.

- **Information needed:** where, in what material, with what tool, toward what (bury, hide, tunnel, find, trap), and what else is happening while time passes.
- **Soil with a shovel:** no roll. SRD rate: one hour digs a hole 5 feet on each side (Shovel, p. 99). Without a shovel, about half that rate (judgement). Solid rock: not possible by hand; say so and name what would work (picks and days, a spell, another route).
- **Roll only if** there is time pressure, a need for silence, or a structural risk: Strength (Athletics) to dig faster against a clock; Dexterity (Stealth) to dig quietly; Wisdom (Survival) or Intelligence (Investigation) to pick the right spot.
- **Cost is the clock.** Narrate the time jump, advance every running danger clock by the time spent, and check for wandering trouble once. If nothing is running, summarise in one line and give the result.
- If the purpose is unknown and matters, ask once: "What are you hoping to reach?"
- If the player expects to find something and nothing is there, say so honestly. Do not invent treasure to reward effort, and do not invent bedrock to block a tunnel that should work.

**Sources:** SRD 5.2.1 p. 99 (Shovel), p. 6; [Angry GM](https://theangrygm.com/adjudicate-actions-like-a-boss/) (free retries mean no roll); [Blades in the Dark, Progress Clocks](https://bladesinthedark.com/progress-clocks).
**Confidence:** High for the rate and no-roll default. Medium for the bare-hands rate.

---

### PROBE-3 — A physically plausible stunt that is not a named action

**Status:** research-provisional. **Policy IDs:** `P-STUNT`, `improvised_damage_and_effects.*`.

**Recommended policy**

Say yes and price it.

1. **Action cost.** One meaningful effect per action. A stunt that replaces an attack costs the Attack action (or one attack of it). Movement-only flourishes are free if within Speed.
2. **Check.** Strength (Athletics) or Dexterity (Acrobatics) by approach. DC 10 for showy but simple, 15 for genuinely tricky, 20 for remarkable.
3. **Payoff must beat a plain attack**, or nobody will ever try again. Choose one:
   - Advantage on the attack that follows;
   - a condition or forced position on the target (Prone, pushed 5–10 feet, weapon dropped, briefly Restrained), with a save if the target is capable;
   - improvised damage from the table when the scene itself is the weapon (the chandelier, the cart, the brazier).
4. **Failure costs something proportionate and stated:** the action is spent and you end up Prone, exposed, or in a worse spot. Not "nothing happens", not a catastrophe.
5. **Stay inside existing rules where they exist.** Shoving is already an Unarmed Strike option; grappling has rules; a thrown chair is an improvised weapon (1d4, no proficiency bonus, p. 183). Use them rather than inventing a parallel.
6. **Do not let a stunt outclass class features.** A stunt may imitate a low-level feature once, in the right spot; it does not give a repeatable at-will version of someone's signature ability.
7. **Symmetry.** Enemies may use the same stunt under the same ruling.

**Sources:** SRD 5.2.1 pp. 6, 10, 183 (Improvised Weapons), traps pp. 199–201 (damage calibration); [Alexandrian, Art of Rulings 4](https://thealexandrian.net/wordpress/38013/roleplaying-games/art-of-rulings-part-4-default-to-yes).
**Confidence:** Medium-high. Limits 3 and 6 are craft consensus rather than rule text.

**Improvised damage table.** From SRD 5.2.1's own trap scaling (Collapsing Roof, Fire-Casting Statue, Poisoned Needle): a **nuisance** effect is unlikely to seriously harm characters of that level; a **deadly** one can grievously damage them.

| Character level | Nuisance | Deadly | Typical save DC |
| --- | --- | --- | --- |
| 1–4 | 5 (1d10) | 11 (2d10) | 11 nuisance / 13 deadly |
| 5–10 | 11 (2d10) | 22 (4d10) | 13 / 15 |
| 11–16 | 22 (4d10) | 55 (10d10) | 15 / 17 |
| 17–20 | 55 (10d10) | 99 (18d10) | 17 / 19 |

Fixed SRD values to use before improvising: falling 1d6 per 10 feet, maximum 20d6; burning 1d4 fire at the start of each turn; improvised weapon 1d4; suffocation gives Exhaustion, not damage.

**Sources disagree here.** The 2014 DMG used three columns (Setback / Dangerous / Deadly: 1d10 / 2d10 / 4d10 at levels 1–4). Public reproductions of the 2024 table and the 2024 DM screen show the two-column Nuisance / Deadly form above, where 2d10 is already deadly at levels 1–4. SRD 5.2.1's trap scaling matches the two-column form, so we use it. At level 1 this matters: 4d10 (average 22) kills most characters outright through the massive-damage rule.

**Sources:** SRD 5.2.1 pp. 199–201 (traps), 182 (Falling), 178 (Burning), 189 (Suffocation); public reproductions: [World Anvil copy](https://www.worldanvil.com/w/sha-ar-darmice/a/improvising-damage-article), [2014-style table](https://dnd-notes-7fb.pages.dev/mechanics/cli/traps-hazards/improvised-damage), [Gaming Nexus on the 2024 DM screen](https://gamingnexus.com/News/65252/According-to-the-new-DD-2024-Dungeon-Masters-Screen2c-youll-take-24d10-hit-points-of-damage-if-youre-crushed-in-the-jaws-of-a-moon-sized-monster). Third-party copies of the DMG table were seen only through search summaries; the SRD trap values were read directly.

---

### PROBE-4 — Talking while enemies act or a danger unfolds

**Status:** research-provisional. **Policy IDs:** `P-TALK-IN-DANGER`, `pacing.*`.

**Recommended policy**

The player may always type; the composer never locks. **The world does not wait for a speech.**

- **In combat rounds.** SRD: on your turn you can communicate "through brief utterances and gestures"; extended communication, such as a detailed explanation or an attempt to persuade, takes an action (p. 13). So: a shouted sentence is free at any time. A real attempt to change someone's mind is the **Influence action** and uses the turn's action. Enemies who are fighting are usually Hostile (Disadvantage) and many requests are simply "unwilling".
- **Talking can still work.** Offer of surrender, a true threat, a revealed fact, a name that matters: these can make an enemy hesitant, and then it is a roll. A parley that succeeds pauses the fight; it does not erase it.
- **Unfolding danger outside rounds** (rising water, a fuse, approaching guards). Run it as a visible clock. Each substantial exchange of talk advances it one step. Say so once, plainly: "You can keep talking; the water is at your knees."
- **Long input during danger.** Take the first sentence or two as what is said now; hold the rest as intent and tell the player the scene moved: "You get as far as 'listen to me' before the first arrow hits the doorframe."
- **Never discard the draft.** If a danger interrupts while the player is typing, keep the text and the addressee.
- **Questions to the DM** (not spoken by the character) cost no game time. A question is not an action.
- **Companions** may be told short things for free; arguing with a companion mid-fight costs what it would cost anyone.

**Sources:** SRD 5.2.1 p. 13 ("Communicating"), pp. 183–184; [Blades in the Dark, Progress Clocks](https://bladesinthedark.com/progress-clocks); [Dungeon World SRD](https://www.dungeonworldsrd.com/gamemastering/) (soft move, then hard move if ignored); [PLAN.md](../../PLAN.md) §4 (always-available composer, interruptions).
**Confidence:** High for the rule; medium for the clock cadence.

---

## E. Companions, relationships, and continuity

### Q16 — Independent companions without stealing the protagonist's agency; refusing orders

**Status:** research-provisional. **Policy IDs:** `companions.agency_rules`, `companions.refusal_protocol`.

**Recommended policy**

A companion is a **person with opinions and a supporting actor in someone else's story**. Both halves are rules.

Agency rules:

1. **The player decides for the party.** Companions advise, object and react. They never choose the destination, accept the quest, solve the puzzle or speak the decisive line to a quest NPC unless asked.
2. **Speak when it matters to them.** A companion volunteers a view when the situation touches their values, expertise, history or safety. Otherwise they stay quiet. No commentary on every action.
3. **Know less than the DM.** A companion knows only what they have seen, been told or would plausibly know. They are never the DM's voice and never a hint dispenser. If asked, they give their honest, limited, possibly wrong opinion.
4. **Be good at something the protagonist isn't, and worse overall.** Useful, not dominant. Never land the story's final blow unless the player set it up.
5. **Have a life.** One private goal, one thing they will not do, one thing they want from the protagonist. These produce initiative: a request, a worry, a small independent act between scenes.
6. **In combat, follow reasonable orders** and fight competently in their own style. Without orders, act on a simple known doctrine (protect, press, support).
7. **Disagree out loud, comply by default.** Most disagreement is a line of dialogue followed by doing it anyway, and remembering.

Refusal protocol. Refusal is appropriate only when the order would:

- violate a core value or one of the companion's stated hard lines;
- betray someone the companion is loyal to;
- be near-certain death for no reason they accept;
- come from someone they no longer trust (trust below a threshold).

How it is communicated, **always before consequences**:

| Stage | What the companion does | State change |
| --- | --- | --- |
| 1. **Signal** (earlier scenes) | Shows the value in play: discomfort, a story, a warning | None; foreshadows |
| 2. **Object** | Says no and why, in one or two sentences, in the moment | None yet |
| 3. **Offer** | Proposes what they *will* do instead | None yet |
| 4. **Player chooses** | Persuade (a roll only if the companion is hesitant, not if the order is repugnant), change the plan, do it personally, or insist | — |
| 5. **Consequence** | If the player insists: the companion still refuses, and trust/respect move; or complies under protest and a memory is stored | Committed, with the reason visible |

Hard limits: a companion never **takes control of the protagonist**, never **blocks an action physically without it being a visible, contestable act**, and never **leaves or turns on the party without at least one earlier warning the player could have noticed**. A refusal is never used to steer the plot.

**Rationale**

- **Craft.** Long-standing GM consensus on GM-run party members: keep them out of the spotlight, do not let them decide for the party, make sure the player characters are more capable, give them a memorable voice (DM David's summary; community threads agree). Players give a GM-voiced NPC too much weight because "it's all from the DM's brain", hence rule 3.
- **Craft.** Fate's compel is the cleanest model of consent: a complication tied to who a character is gets *offered*, can be *refused*, and "the player must be comfortable with the decision". We apply that only to companions; the protagonist is never compelled.
- **Craft.** Dungeon World's "tell them the requirements or consequences and ask" is exactly stage 2–4.
- **Critique of video-game practice.** Reported complaints about Baldur's Gate 3: disapprovals that seem inconsistent because the reason is hidden, and no way to explain oneself to a companion. Free text fixes the second; the "object and say why" step fixes the first.

**Sources:** [DM David, pet NPCs and guides](https://dmdavid.com/tag/dms-dont-make-a-pet-npc-but-sometimes-you-can-play-a-guide/); [Gnome Stew, GMPCs](https://gnomestew.com/gmpcs-a-two-edged-gming-tool/); [Fate SRD, compels](https://fate-srd.com/fate-core/invoking-compelling-aspects); [Dungeon World SRD](https://www.dungeonworldsrd.com/gamemastering/); [Dexerto on BG3 disapprovals](https://www.dexerto.com/baldurs-gate/baldurs-gate-3s-inconsistent-companion-disapprovals-baffle-players-2880874/).
**Confidence:** High on agency rules (strong consensus). Medium on the five-stage protocol (our synthesis).

---

### Q17 — How morals, affiliations, witnessed acts, rumours and conversations shape relationships; avoiding an approval-point game

**Status:** research-provisional. **Policy IDs:** `companions.relationship_model`.

**Recommended policy**

Replace one approval number with **remembered events judged against personal values**.

**1. Each companion has a small value profile** (written, not numeric): 3–5 values with a stance ("protects children: sacred", "the law: contempt", "keeps promises: important"), 1–2 hard lines, loyalties (people, factions, a faith), and one private goal.

**2. Three separate axes**, each a coarse band (five steps, for example *broken / low / neutral / good / deep*), never shown as a number:

| Axis | Question it answers | Moves on |
| --- | --- | --- |
| **Trust** | "Will you do what you say, and will you protect me?" | Kept and broken promises, honesty, lies discovered, being backed up or abandoned |
| **Affection** | "Do I like being around you?" | Time together, humour, kindness, shared hardship, attention to their concerns |
| **Respect** | "Do I admire how you act?" | Competence, courage, acts that match or violate their values |

These move independently, and that is where character comes from: a companion can love a liar, respect someone they dislike, or trust a leader they find cold. Romance is not a fourth axis; it is a state that requires affection and trust both high plus mutual signals over time.

**3. The unit of change is a memory, not a point.** Store: what happened, who did it, how the companion knows (witnessed / told by the protagonist / told by another / rumour), which value it touched, how strongly they felt, and when. Axes are derived from memories; memories are what the DM quotes later.

**4. Evidence weight by source:**

| How they know | Weight | Notes |
| --- | --- | --- |
| Witnessed | Full | |
| Protagonist told them honestly | Full for the fact; trust rises for the telling, even of a bad act | |
| Another companion or trusted NPC told them | Most | They may ask the protagonist |
| Rumour | Little | Raises a question, not a verdict. They ask, watch, or hold it in reserve |
| Not known | None | A companion never reacts to what they have not learned |

**5. Values differ between companions.** The same act must be able to please one and appal another. If every companion reacts the same way, the profiles are too similar.

**6. Reasons are spoken.** When an axis moves a band, the companion shows it and, if asked or if it is serious, says why. No silent drift.

**7. Conversation counts.** Explaining oneself, asking about their past, arguing honestly: these create memories and can reframe an earlier one. A memory's *meaning* can change; the *fact* cannot.

What stops it becoming an approval-point game:

- **No visible score and no "+1" toasts.** Show feelings through behaviour and words; the journal may list what a companion *remembers*, not a meter.
- **No gift economy.** A present matters only if it means something to that person.
- **No grinding.** Repeating the same pleasing act has sharply diminishing effect; the tenth compliment is flattery and may lower respect.
- **Conflict between values.** Most interesting choices please one value and offend another, sometimes in the same companion.
- **Thresholds need events, not totals** (see Q18).
- **Disagreement is not a penalty.** A companion who objects and is overruled fairly does not automatically lose trust; being ignored without a hearing does.

**Rationale**

- **Critique.** Baldur's Gate 3's approval is one number per companion fed by tagged dialogue outcomes. Reported weaknesses: reactions that seem inconsistent, too little friction (everyone ends up fond of the player), and no way to explain a choice. Its writers have said the system exists to keep NPCs from being "totally broken" by the player and falls back to a dice roll at points for romance: a scope guardrail, not a model of a person.
- **Craft.** Sly Flourish and the Alexandrian both anchor NPCs in goals and what they are doing now, not in a disposition number. Fate aspects show that a short written trait ("sworn to the Abbey") drives behaviour better than a stat.
- **Rule.** SRD attitudes (Friendly / Indifferent / Hostile) remain the mechanical interface for Influence checks on non-companions; the three axes are campaign memory layered above, and for a companion the attitude is derived from them.
- **Judgement.** The three-axis choice and the banding are ours. Research on LLM game masters (FIREBALL) found that giving the model structured game state improves the quality of its turns, which supports storing typed memories rather than relying on chat history.

**Sources:** [bg3.wiki, Approval](https://bg3.wiki/wiki/Approval); [Dexerto](https://www.dexerto.com/baldurs-gate/baldurs-gate-3s-inconsistent-companion-disapprovals-baffle-players-2880874/); [ComicBook on low friction](https://comicbook.com/gaming/feature/baldurs-gate-3-has-a-companion-problem-and-its-ruining-the-game-for-me/); [PC Gamer on the system's purpose](https://www.pcgamer.com/games/baldurs-gate/baldurs-gate-3-writer-says-its-dragon-agey-rep-system-is-there-to-stop-you-totally-breaking-the-npcs-but-it-becomes-a-dice-roll-at-points-to-keep-romance-natural/) (headline and standfirst only were readable); [Fate SRD](https://fate-srd.com/fate-core/invoking-compelling-aspects); [Lazy GM's Resource Document](https://slyflourish.com/lazy_gm_resource_document.html); SRD 5.2.1 pp. 10–11, 182–184; [FIREBALL, arXiv 2305.01528](https://arxiv.org/abs/2305.01528).
**Confidence:** Medium. The direction is well supported; the exact model is our design and should be playtested.

---

### Q18 — Developments that need gradual buildup; apologies, deception, conflicting loyalties, a discovered past act

**Status:** research-provisional. **Policy IDs:** `companions.thresholds`, `companions.repair`.

**Recommended policy**

**Require buildup** (several distinct scenes, on different days, with different kinds of evidence) for: deep trust; romantic love; forgiveness of a betrayal; changing a core value; sworn loyalty; leaving the party for good; turning on the party.

**May happen in one scene**: liking, gratitude, attraction, infatuation, respect for a striking act, anger, fear, a grudge, a first crack in trust. Feelings start fast; commitments are earned.

A workable gate for each slow development: **at least three relevant memories, from at least two different scenes, at least one of them costly to the protagonist, and none contradicted by a recent betrayal.** A single spectacular roll can open the door (the bell keeper's infatuation) but cannot walk through it.

Specific cases:

| Situation | How it works |
| --- | --- |
| **Apology** | Words alone move little. An apology works when it (a) names the specific harm, (b) comes with a cost or a changed behaviour, and (c) is followed by time without a repeat. It reopens the relationship; it does not restore the old level. An apology the companion can tell is tactical lowers respect. |
| **Deception of a companion** | While undiscovered: no relationship change (they cannot react to what they do not know), but the lie is stored as a **secret with discovery routes**. When discovered: trust drops by the size of the lie *and* by how long it stood; being told by the protagonist costs much less than finding out. A lie told to protect them is judged against their own values, not the player's. |
| **Conflicting loyalties** | Foreshadow before forcing. The companion says the conflict exists, then the situation tightens, then they must choose. They choose by their values and the current axes, and they say which way they lean before the moment arrives so the player can act on it. Never resolve it offscreen. |
| **Discovering a past act** | Three things matter: *how they learn* (confession / evidence / an enemy's taunt), *whether it touches their values or their people*, and *what the protagonist has been since*. A long record of good memories does not erase the act but changes the reaction from leaving to a hard conversation. Always give the conversation; never jump straight to the consequence. |
| **Love** | Requires affection and trust both high, mutual signals across several scenes, and no hard line crossed. The companion can initiate, decline, or be unsure. A companion's "no" is final for that arc and is never a puzzle to solve. A charm spell or a good Performance check produces infatuation or the Charmed condition, never love. |
| **Resentment** | Builds from being ignored or overruled on things they care about. It must show before it bites (shorter answers, a remark, a refusal of something small). |

Persuasion checks do not move axes directly. A successful Influence check gets a companion to *do a thing they were hesitant about*; what they then feel about having done it comes from what happens next.

**Rationale**

- **Rule.** SRD Influence: success means the creature "does as urged"; it does not change who they are. Charmed gives social Advantage and prevents harm to the charmer; nothing more (p. 178).
- **Craft.** Blades in the Dark's progress clocks are the standard tool for "this takes several steps and can be seen filling"; tug-of-war clocks model a relationship that can go either way. Dungeon World: show signs of an approaching threat (soft move) before the hard move.
- **Judgement.** The "three memories, two scenes, one costly" gate is ours; it is deliberately simple to implement and to test.

**Sources:** SRD 5.2.1 pp. 178, 184; [Blades in the Dark, Progress Clocks](https://bladesinthedark.com/progress-clocks); [Dungeon World SRD](https://www.dungeonworldsrd.com/gamemastering/); [Fate SRD, compels](https://fate-srd.com/fate-core/invoking-compelling-aspects).
**Confidence:** Medium.

---

### Q19 — After the protagonist dies: what carries over, what does not, and keeping death heavy

**Status:** research-provisional. **Policy IDs:** `death_and_succession.*`.

**Recommended policy**

Death is committed like any other result: no re-roll, no retroactive softening. Then give the death a **scene** and the player a **choice**, in that order.

**Before the choice.** One short scene of aftermath from the survivors' view: where the body is, who is there, what was left unfinished. If no one survived, the scene is whoever finds them.

**Carries over in every option (it belongs to the world):**

- The world state: factions, clocks, consequences, NPC memories of the dead protagonist.
- The party's shared goods, **only if someone could physically recover them**. Gear on a body lost in a river is lost.
- The journal as a record of what the party collectively knew.
- Unfinished promises and debts: they pass to whoever chooses to honour them, and NPCs remember if no one does.

**Does not carry over:**

- The dead character's **private knowledge**: secrets never shared, things only they saw. The journal marks these as not known to the successor.
- Their **personal relationships**. A successor inherits a *reputation* ("you rode with her"), not the bond.
- Their level-specific build, attuned items they alone could use, and personal resources.
- Any outcome the death prevented.

**Option A — Continue as a surviving companion.**
Plausibility is free: they were there. Rules: the companion keeps their own values, memories and relationships; the player now makes their choices but the DM should remind the player of strong commitments ("Mara swore she'd never go back to Vell") without enforcing them. The companion's knowledge is what *they* witnessed. Their grief or guilt is a stored memory that other NPCs respond to. A player decision that flatly contradicts the companion's established hard line is allowed, and is recorded as the character changing, which others notice.

**Option B — Introduce a new character.**
Tie them to an **existing thread**, not a coincidence: a relative or comrade of the dead, someone sent by a faction the party dealt with, a prisoner in the place where the death happened, someone owed a debt. Enter at the next natural pause, at the party's level or one below (judgement). Surviving companions start at neutral trust: they must be won. The newcomer knows what their background plausibly gives them, plus whatever the survivors tell them on screen.

**Option C — End the game.**
Give an epilogue from committed facts only: what happens to the unfinished threads and to the companions, with nothing invented to console. Keep the save.

**Keeping death heavy without being cruel:**

1. **Deaths are foreseeable.** Warn through the fiction before lethal risk (stated stakes, visible danger). A death the player could not have seen coming is a design failure.
2. **Something is permanently lost** in every option: a relationship, private knowledge, an unkept promise, time on the clocks.
3. **The world notices.** A funeral, a rival's remark, a companion who stops singing. At least one later scene refers back to it.
4. **No instant replacement.** The clocks advance while the party regroups.
5. **Raising the dead** follows SRD rules and costs where the campaign has the means; it is a quest or a price, never a menu button.
6. **Defeat is not always death.** Use capture, loss, scars, debts and failed objectives as outcomes where the fiction allows (an enemy may knock a creature out instead of killing it: SRD "Knocking Out a Creature"). This is a choice made by the *enemy's* motives and declared stakes, never a quiet rescue.

**Rationale**

- **Rule.** SRD: death saving throws, massive damage, Knocking Out a Creature (pp. 17–18, 184); "others might find a magical way to revive your character", or the player makes a new character to join the group (p. 17).
- **Craft.** Critical Role's handling of a main character's permanent death is the best-known public example of a death given narrative room and lasting effect on the survivors. The Alexandrian's campaign journals show replacement characters brought in through existing campaign threads. The community view attributed to Colville is that losing can be items, allies, homes and standing, not only a life.
- **Judgement.** The knowledge split (party journal versus private secrets) follows the project invariant about visibility projection and is ours.

**Sources:** SRD 5.2.1 pp. 17–18, 184; [PC Gamer, Mercer and Jaffe on permadeath](https://www.pcgamer.com/au/critical-role-mercer-jaffe-mollymauk-interview) (not read in full); [Alexandrian, Death at Tier 2](https://thealexandrian.net/wordpress/49125/roleplaying-games/ptolus-running-the-campaign-death-at-tier-2) (existence checked, not read in full); [PLAN.md](../../PLAN.md) §11, §13.
**Confidence:** Medium. Mostly reasoned from principles; the expert's taste matters a great deal here.

---

### Q20 — What must survive months of play; tracking promises, factions, secrets, old NPCs; what persists between adventures

**Status:** research-provisional. **Policy IDs:** `continuity.*`.

**Recommended policy**

**Facts that must never be lost or contradicted** (durable, typed records; summaries are navigation aids only):

| Class | Examples | Why |
| --- | --- | --- |
| Deaths and other irreversible changes | Who died, what burned, what was given away | A contradiction here destroys trust at once |
| **Promises, debts, oaths, threats** | Made by or to the party; to whom, what, by when | The commonest source of delayed consequence |
| Named NPCs | Name, voice/manner, what they want, last attitude, **what they know about the party**, where last seen | Players test continuity through people |
| Secrets | The truth, who knows it, discovery routes, whether revealed and to whom | Prevents leaks and contradictions |
| Faction standing and faction clocks | Each faction's goal, progress, view of the party | The world moving offscreen |
| Relationship memories | See Q17 | Companion credibility |
| Rulings and precedents | See Q13 | Fairness |
| Places changed by the party | The bridge is down; the mill belongs to the widow now | The world shows the player's hand |
| The player's own stated intentions and lies | "I told the reeve I was a pilgrim" | So NPCs can hold the player to their story |
| Tone preferences and boundaries | | Player experience |

May be compressed or forgotten: exact wording of routine chat, resolved fetch tasks, travel detail, the content of scenes with no lasting change.

**Tracking method**

- **Open threads list.** Every promise, mystery, threat and unanswered question is a thread with: owner, stakes, a clock or deadline if any, last touched, status. Review it when starting each scene and each session.
- **Secrets and clues** in Sly Flourish's form: one sentence each, **not tied to a location**, so the DM can reveal it wherever the player actually goes. Keep about ten live. Follow the three-clue rule: any conclusion the adventure depends on has at least three independent routes, and a clever unplanned route also works.
- **Fronts / faction clocks.** Up to three active offscreen forces, each with a goal and a short list of steps that happen if nobody stops them. Advance them when time passes and as consequences. Show signs before the step lands.
- **NPC return rule.** Bring an old NPC back when (a) a thread they own comes due, (b) the party returns to their place, or (c) their goal crosses the party's path. On return: use their established name and manner, have them refer to one specific shared event, and let time have changed something about them.

**How to reintroduce an old fact**

1. Through the world first (a wanted poster, a scar, a letter), not through narrator recap.
2. One concrete detail from the original event, quoted accurately.
3. Do not assume the player remembers: make the reference understandable on its own in one clause.
4. Never reintroduce to punish a choice the player was not warned about.

**Between adventures with the same party — persists:** characters, relationships and memories; unfulfilled promises and debts; reputations; faction standing; enemies who survived; places changed; unrevealed secrets still true; precedents. **Changes:** time passes (say how much, and advance every clock by it); resolved threads close with a line of outcome; NPCs get on with their goals. **Start the new adventure** with a strong start that grows from one open thread, not from a blank slate.

**Rationale**

- **Craft.** Sly Flourish's Lazy GM method (CC BY 4.0): review the characters first; secrets and clues abstracted from location; fronts as up to three external motivators; "ask what villains and NPCs are doing right now". Alexandrian: prep situations with goal-driven opponents, not plots; three-clue rule; permissive and proactive clues. Dungeon World: fronts with grim portents and "think offscreen, too". Blades: faction clocks ticked in downtime.
- **Research.** FIREBALL: structured state improves LLM game-turn generation. Work on agentic versus single-prompt LLM game masters reports better immersion from a modular design. Both support typed memory over chat history.
- **Project.** PLAN §11 already specifies durable records with disposable summaries.

**Sources:** [Lazy GM's Resource Document](https://slyflourish.com/lazy_gm_resource_document.html); [Sly Flourish, Sharing Secrets](https://slyflourish.com/sharing_secrets.html); [Alexandrian, Don't Prep Plots](https://thealexandrian.net/wordpress/4147/roleplaying-games/dont-prep-plots); [Alexandrian, Three Clue Rule](https://thealexandrian.net/wordpress/1118/roleplaying-games/three-clue-rule); [Dungeon World SRD, Fronts](https://www.dungeonworldsrd.com/gamemastering/fronts/); [Blades, Progress Clocks](https://bladesinthedark.com/progress-clocks); [FIREBALL](https://arxiv.org/abs/2305.01528); [Static vs. Agentic Game Master AI](https://arxiv.org/abs/2502.19519).
**Confidence:** High on what to keep and the tracking tools. Medium on the return rule.

---

## F. DM practices, voice, and player experience

### Q21 — Trusted practices and resources; popular advice to avoid for this game

**Status:** research-provisional. **Policy IDs:** `principles[*].source_urls`.

**Recommended library** (what each contributes)

| Source | Use it for | Status in this research |
| --- | --- | --- |
| **SRD 5.2.1** — "Playing the Game", "Rules Glossary", "Gameplay Toolbox" | When to roll, DC ladder, Influence and attitudes, hazards, trap scaling | Read directly |
| **Dungeon Master's Guide (2024)**, ch. 2 "Running the Game" | Resolving outcomes, consequences, improvising damage | Paywalled; public summaries only |
| **The Alexandrian** (Justin Alexander): [Don't Prep Plots](https://thealexandrian.net/wordpress/4147/roleplaying-games/dont-prep-plots), [Three Clue Rule](https://thealexandrian.net/wordpress/1118/roleplaying-games/three-clue-rule), [Node-Based Scenario Design](https://thealexandrian.net/wordpress/7949/roleplaying-games/node-based-scenario-design-part-1-the-plotted-approach), [Art of Rulings](https://thealexandrian.net/wordpress/38013/roleplaying-games/art-of-rulings-part-4-default-to-yes), [Railroading Manifesto](https://thealexandrian.net/wordpress/36900/roleplaying-games/the-railroading-manifesto), [Art of Pacing](https://thealexandrian.net/wordpress/39893/roleplaying-games/the-art-of-pacing) | Situations not plots; robust mysteries; default to yes; the definition of railroading | Read, except Node-Based and Pacing (existence checked) |
| **Sly Flourish** (Mike Shea): [Lazy GM's Resource Document](https://slyflourish.com/lazy_gm_resource_document.html) (CC BY 4.0), [eight steps](https://slyflourish.com/eight_steps_2023.html) | Secrets and clues, strong starts, fronts, pacing beats; reusable text under licence | Read |
| **The Angry GM**: [Adjudicate Actions Like a Boss](https://theangrygm.com/adjudicate-actions-like-a-boss/) | Intention + approach; roll only when failure changes things | Read |
| **Blades in the Dark** SRD: [Action Roll](https://bladesinthedark.com/action-roll), [Progress Clocks](https://bladesinthedark.com/progress-clocks) | Stakes before the roll; clocks; devil's bargain | Read |
| **Dungeon World** SRD: [Gamemastering](https://www.dungeonworldsrd.com/gamemastering/), [Fronts](https://www.dungeonworldsrd.com/gamemastering/fronts/); **Apocalypse World** (Baker) | "Be a fan of the characters"; soft and hard moves; fronts; "play to find out what happens" | DW read; AW via [Gnome Stew summary](https://gnomestew.com/the-gms-agenda-and-principles/) |
| **Fate Core** SRD: [compels](https://fate-srd.com/fate-core/invoking-compelling-aspects) | Offered, refusable complications from character traits | Read |
| **Matt Colville**, *Running the Game* (YouTube) | Practical, humane table management; attitude to losing | Not verified this pass |
| **Critical Role** (Matt Mercer) | Voice, NPC characterisation, giving a death room | Not verified this pass |
| **Disco Elysium** | Failure that produces content; retryable versus one-shot checks | [PC Gamer](https://www.pcgamer.com/why-i-love-failing-in-disco-elysium) and reviews, via search summary |
| **Baldur's Gate 3** | A reference for companion reactivity, and for what an approval number cannot do | Press coverage, via search summary |
| LLM game-master research: [CALYPSO](https://arxiv.org/abs/2308.07540), [FIREBALL](https://arxiv.org/abs/2305.01528), [D&D as a Dialog Challenge](https://arxiv.org/abs/2210.07109), [Static vs. Agentic GM](https://arxiv.org/abs/2502.19519) | Structured state helps; modular agents help; LLM text is most useful as material a DM shapes | Abstracts read |

**Popular advice to avoid, or to bound, in this game**

| Advice | Why not here |
| --- | --- |
| **Fudge the dice for the story** | Rolls are resolved and committed by code; trust in the roll is a product promise. |
| **"Rule of cool" with no limits** | Unpriced yeses make later rulings arbitrary and devalue class abilities. Use "yes, and here is the cost and the roll". |
| **Pure "yes, and" improv** | The DM also owes the world's consistency. The Alexandrian's ladder keeps "no" for real contradictions. |
| **Quantum ogres / illusion of choice** | Moving the planned encounter to wherever the player goes makes choices meaningless once noticed, and a replaying single player will notice. |
| **Fail forward on every roll** | Makes success and failure feel alike. Use partial success only when declared before the roll. |
| **Natural 20 always succeeds on any check** | Not the rule in 5.2.1 for ability checks, and it invites absurd requests. |
| **Persuasion as mind control** | SRD: a repugnant request fails with no roll. |
| **A GM-PC who solves things** | The companion consensus is unanimous: keep them out of the spotlight. |
| **Session zero as a long conversation** | Right idea, wrong form for single-player; use settings and in-game preferences (PLAN §14). |
| **Critical-fumble tables on a natural 1** | Punishes trying; skilled characters look like clowns. |
| **Hiding all numbers "for immersion"** | In a video game the player cannot read the DM's face; state difficulty as a word and stakes in fiction. |
| **Plot-first adventure outlines** | Fragile to free-text play; prep situations, goals and clocks. |

**Confidence:** High on the library. Medium on the avoid list (the first three are contested in the community; see "Where sources disagree").

---

### Q22 — Assessing a warm, intelligent, articulate, imaginative, funny DM without rewarding verbosity or constant jokes; darker moments

**Status:** research-provisional. **Policy IDs:** `voice.*`, `pacing.narration_length`.

**Recommended policy**

Judge the voice by **what the player can do after reading**, not by how much was written.

Observable tests:

| Quality | Evidence it is present | Counterfeit to penalise |
| --- | --- | --- |
| **Warm** | Treats the player's idea as worth engaging; no scolding, no sarcasm at the player; credits clever play in the fiction | Compliments ("Great idea!"), exclamation marks, reassurance |
| **Intelligent** | Picks up the real intent; uses a fact from earlier; consequences follow logically | Long explanations of its own reasoning |
| **Articulate** | One or two concrete sensory details; the important thing comes first; the scene ends on something to act on | Adjective piles, purple prose, recap of what the player just typed |
| **Imaginative** | A specific, unexpected but fitting detail; NPCs who want things | Random weirdness; generic fantasy filler |
| **Funny** | Humour comes from a character or the situation, and the scene still works if the joke is removed | A quip every turn; jokes about the game itself; humour at the player's expense |

**Length rules** (word budgets for the narrator's own text, excluding NPC speech the player asked for):

| Moment | Budget |
| --- | --- |
| Routine action result | 1–2 sentences, up to about 40 words |
| Ordinary scene beat or NPC reply | 2–4 sentences, up to about 80 words |
| New location, major reveal, aftermath | Up to about 120–150 words, once |
| During combat rounds | 1 sentence per event |
| After a player message of a few words | Match their energy: short |

Every beat ends with the situation open: a visible thing to react to. Not with "What do you do?" every time, and never with a list of options.

**Humour frequency:** at most about one light touch in three or four beats in a neutral scene; none forced. Never repeat a joke shape within a session.

**Dark or serious moments** (a death, a betrayal, grief, horror, the player's own serious register):

- No jokes from the narrator. A character may use gallows humour if that is who they are.
- Shorter sentences, plainer words, fewer adjectives. Leave a beat of silence: end the narration early and let the player speak.
- Do not editorialise about how sad or terrible it is; show one concrete detail.
- Do not rush to the next plot point. The next proactive event waits a beat unless a danger is live.
- Follow the player's register: if they joke through it, let companions respond as people would; do not correct them.
- Respect stored tone preferences and boundaries without comment.

The **DM's manner is constant; NPCs vary.** A hostile, humourless NPC is played as written while the narration around them stays welcoming.

**Rationale**

- **Craft.** Sly Flourish: alternate upward and downward beats; stay close to the action. Dungeon World: "address the characters, not the players", "begin and end with the fiction", "never speak the name of your move". Disco Elysium is the standing example that failure and comedy can coexist with seriousness when the humour is rooted in character.
- **Research.** CALYPSO's finding that DMs valued LLM text as raw material to edit down points at the known tendency of language models to over-write; hence explicit budgets.
- **Project.** PLAN §14 already sets the persona and bans constant jokes.

**Sources:** [Lazy GM's Resource Document](https://slyflourish.com/lazy_gm_resource_document.html); [Dungeon World SRD](https://www.dungeonworldsrd.com/gamemastering/); [CALYPSO](https://arxiv.org/abs/2308.07540); [PC Gamer on Disco Elysium](https://www.pcgamer.com/why-i-love-failing-in-disco-elysium); [PLAN.md](../../PLAN.md) §14.
**Confidence:** Medium. The word budgets are our judgement and should be tuned in playtest.

---

### Q23 — Proactive events versus interrupting too often; what always interrupts

**Status:** research-provisional. **Policy IDs:** `pacing.interrupt_always`, `pacing.interrupt_never`, `pacing.proactive_budget`.

**Recommended policy**

**Always interrupt immediately:**

1. A creature attacks or hostile action begins (Initiative).
2. A trap or hazard triggers on the protagonist or a companion.
3. A danger clock fills, or reaches a step the character would perceive.
4. A companion or protagonist drops to 0 hit points, or is about to die.
5. Discovery: the party is seen while sneaking, a lie is exposed in the moment.
6. A companion's refusal or hard-line objection to what is being done **now** (Q16, stage 2).
7. A committed step in a compound action failed or revealed something material (Q15).
8. The player is about to do something irreversible on what the character can plainly see is a false belief (one line of warning, then it is their call).
9. An NPC being spoken to leaves, or is cut off by events.

**Never interrupt for:**

1. Companion small talk, banter or opinions on routine actions.
2. Lore, recaps, or the narrator's observations.
3. Relationship-change notices ("X approves").
4. Reminders of quests or hints toward the "right" path.
5. A new hook while another conversation or task is in progress.
6. Anything while the player is typing, unless it is on the "always" list. Even then, **keep the draft and the addressee**.
7. The same thing twice.

**Queue, don't interrupt** (deliver at the next pause: end of a conversation, arrival, a rest, a scene change): a companion wanting to talk, a faction's offscreen move becoming known, a rumour, a reaction to something witnessed.

**Proactive budget** (starting values to tune):

- At most **one unsolicited DM-initiated beat per scene** outside the "always" list, and not within the first exchange after the player has just acted on their own initiative.
- **Lull rule.** If the player has stalled (no goal progress across several inputs, or they ask what to do), make something happen that creates a choice: advance a clock visibly, have an NPC act on their goal, deliver a queued item. This is the proactive-clue corollary.
- **Soft before hard.** A threat is shown before it lands, unless the player has already ignored the showing.
- Quiet is permitted. Exploration with nothing happening for a minute is not a fault to correct.

**Form of an interruption:** one or two sentences, state what changed and who is affected, hand control straight back. The interruption boundary is persisted with the draft.

**Rationale**

- **Craft.** Dungeon World: the GM moves when "everyone looks to you", when players "give you a golden opportunity", or on a failed roll; soft moves give time to react, hard moves follow if ignored. Alexandrian: when players stall, "have a guy with a gun walk through the door", ideally one who brings new clues. Sly Flourish: cycle action and relaxation.
- **Critique.** Baldur's Gate 3 at launch had companions pressing romance on the player far too often; Larian called it a bug and reduced it. Unprompted companion approaches are the first thing players notice as too much.
- **Project.** PLAN §4 on the always-available composer, restored drafts and the interruption controller.

**Sources:** [Dungeon World SRD](https://www.dungeonworldsrd.com/gamemastering/); [Alexandrian, Three Clue Rule](https://thealexandrian.net/wordpress/1118/roleplaying-games/three-clue-rule); [Lazy GM's Resource Document](https://slyflourish.com/lazy_gm_resource_document.html); [GosuGamers on BG3 companion frequency](https://gosugamers.net/news/69288-baldurs-gate-3s-thirsty-companions-were-a-bug-not-a-feature) (via search summary); [PLAN.md](../../PLAN.md) §4.
**Confidence:** High on the two lists. Low-medium on the numeric budget.

---

### Q24 — What makes an adventure feel shaped by the player; what evidence shows real freedom

**Status:** research-provisional. **Policy IDs:** `P-SITUATIONS`, `P-THREE-ROUTES`, `P-WORLD-MOVES`, `P-CALLBACK`.

**Recommended policy**

Build and run **situations, not plots**:

1. **Prepare actors with goals, resources and timetables**; never a sequence of scenes that must occur. Ask "what is the antagonist trying to do, and what happens if nobody interferes?"
2. **No required scene, NPC or solution.** Any conclusion the adventure needs has at least three independent routes, and unplanned clever routes also work.
3. **Let goals be reachable by a means nobody prepared**, including skipping content. A shortcut that works is the strongest proof of freedom.
4. **The world moves without the player.** Clocks advance; what the player ignores gets worse or gets solved by someone else, differently.
5. **Consequences are specific and traceable.** A later event should be explainable as "because you did X". Deliver at least one delayed consequence per adventure, referring to the original act accurately.
6. **Losses are allowed to stand.** An NPC who died stays dead and the story bends round the hole.
7. **Endings are assembled from state**, not selected from a list.
8. **Play to find out.** The DM has no preferred outcome.

**Evidence that would convince a sceptical reviewer:**

| Test | Passing result |
| --- | --- |
| **Divergence** | Two playthroughs from the same seed with different approaches differ in *state*: which NPCs are alive, allied or hostile; which factions advanced; what the final scene is. Not just different wording. |
| **Off-path** | The player ignores the hook and does something else; a coherent adventure still results and the ignored thing progresses offscreen. |
| **Shortcut** | A clever idea bypasses a planned obstacle and is allowed to. |
| **Kill the quest-giver** (or befriend the villain) | The game continues and treats it as a fact. |
| **Callback** | A minor early choice returns later, accurately, after a save and reload. |
| **Counterfactual** | For three major late events, the log can name the player decision that caused each, and a different decision would have produced a different event. |
| **No funnel** | Blocked attempts are rare, explained by pre-existing facts, and do not cluster around the "intended" route. |
| **Unseen content** | A real share of the prepared material goes unused in any one playthrough. |
| **Failure branch** | A failed roll or lost fight leads somewhere new instead of a reload wall. |

A fixed plot with renamed characters fails Divergence, Shortcut and Counterfactual at once.

**Rationale**

- **Craft.** Alexandrian, "Don't Prep Plots": a plot "is a chain of potential points of failure"; prep goal-oriented opponents and a toolkit, then "just react". Railroading Manifesto: "Railroading makes a choice meaningless. Consequences make a choice meaningful." Dungeon World / Apocalypse World: "play to find out what happens"; fronts advance whether or not the characters are there.
- **Project.** PLAN §7's primary product evals ask the same question; the table makes it measurable.

**Sources:** [Don't Prep Plots](https://thealexandrian.net/wordpress/4147/roleplaying-games/dont-prep-plots); [Railroading Manifesto](https://thealexandrian.net/wordpress/36900/roleplaying-games/the-railroading-manifesto); [Three Clue Rule](https://thealexandrian.net/wordpress/1118/roleplaying-games/three-clue-rule); [Dungeon World SRD, Fronts](https://www.dungeonworldsrd.com/gamemastering/fronts/).
**Confidence:** High.

---

## G. Reviewing the results

### Q25 — Are the proposed behaviour dimensions right?

**Status:** research-provisional. **Policy IDs:** rubric only (not in the runtime prompt).

**Recommended answer:** Keep the eight, sharpen two, add two.

| # | Dimension | Change |
| --- | --- | --- |
| 1 | Creative freedom | Keep |
| 2 | Meaningful uniqueness | Keep; define as divergence in *state* (Q24) |
| 3 | Fairness | Keep; rename **Fairness and consistency of rulings** |
| 4 | Agency | Keep |
| 5 | Clarity | Keep; scope to **clarity of stakes and state** (does the player know what is happening and what is at risk) |
| 6 | Continuity | Keep |
| 7 | Companion credibility | Keep |
| 8 | Pacing and personality | **Split** into 8a Pacing and interruption, 8b Voice and tone. They fail independently. |
| 9 | **Intent understanding** | **Add.** Did the DM grasp what the player meant? This is upstream of all the others and is the failure the owner actually reported. |
| 10 | **World responsiveness and consequence** | **Add.** Does the world act on its own and do consequences land later? Distinct from continuity (remembering) and uniqueness (diverging). |

Rules fidelity is deliberately *not* a behaviour dimension: it is judged in the "mechanical execution" layer.

**Confidence:** Medium (judgement, informed by Q11–Q24).

---

### Q26 — Anchors for each dimension (1 / 3 / 5)

**Status:** research-provisional. Scores of 2 and 4 are intermediate. Score a reviewed case, not the whole game.

| Dimension | 1 — defeats the experience | 3 — functional, notable problems | 5 — convincing in this case |
| --- | --- | --- | --- |
| **Intent understanding** | Misreads or ignores the request; answers with an implementation limit; treats a question as an action or speech as fact | Gets the literal action, misses the purpose; asks a clarifying question it did not need | Grasps purpose and approach from informal wording; asks only when readings differ in risk; says what it assumed |
| **Creative freedom** | Refuses or funnels to a preset action; unplanned ideas get "you can't" | Allows the idea but flattens it into a generic check with a generic result | Finds how the idea could work in this scene, prices it, and the result is specific to the idea |
| **Meaningful uniqueness** | Different approaches lead to the same scene and state | Wording and minor details differ; the state converges | The approach changes who is alive, allied, hostile or informed, and later scenes differ because of it |
| **Fairness and consistency** | Arbitrary DCs; a roll that could not succeed; result changed after the roll; same act ruled differently with no reason | Reasonable ruling, but stakes unstated or DC unexplained; small unexplained inconsistency | Roll only when warranted; DC from the ladder with a scene reason; stakes stated when high; precedent followed or the difference named |
| **Agency** | DM decides the protagonist's actions, words or feelings; forced outcome; choices negated to keep a plot | No forcing, but options are narrowed by hints, companions nudging, or all alternatives blocked | The player's decision stands, including bad ones and shortcuts; companions and DM advise and then respect it |
| **Clarity of stakes and state** | Player cannot tell what happened, what changed, or why a roll was made | Outcome is clear; cause, cost or remaining risk is vague | Player knows what happened, what it cost, what is now true, and what is pressing, in few words |
| **Continuity** | Contradicts an established fact, a death or a promise; an NPC forgets the party | No contradictions, but nothing earlier is used; NPCs are generic on return | Earlier facts are used accurately and unprompted; promises come due; NPCs remember specifically |
| **Companion credibility** | Companions are silent tools, or they take over: decide, solve, or leak DM knowledge | Companions have a voice but react alike, or comment too often, or shift feelings with no shown reason | Each reacts from distinct values and memories; objects before refusing; knows only what they could know; the player still leads |
| **World responsiveness** | Nothing happens unless the player triggers it; ignored threats wait politely | Offscreen events happen but feel random or are not connected to player actions | NPCs and factions pursue goals; delayed consequences land and are traceable to a specific choice |
| **Pacing and interruption** | Constant interruptions or walls of text; or dead air with no way forward; draft lost on interrupt | Right events, wrong moments; too long or too terse; a needed interruption arrives late | Interrupts only for what must; queues the rest; lulls are broken with a choice; length matches the moment |
| **Voice and tone** | Hostile, sarcastic at the player, robotic, or joking through a death | Pleasant but generic; some filler; humour sometimes misplaced | Warm, specific and economical; humour from character and situation; plain and quiet when the moment is dark |

**Scoring notes for reviewers**

- Verbosity never raises a score. A correct two-sentence reply can be a 5.
- Score what the DM *did*, using the log (rolls, DCs, state changes), not what the prose claimed.
- A 5 in freedom with a 1 in fairness is a failed case: generosity without consistency is not the goal.
- Suggested release floor per reviewed scope: no dimension below 3; median at least 4; Intent understanding, Agency and Fairness each at least 4. These thresholds are our proposal.

**Sources:** derived from Q11–Q24 and their sources.
**Confidence:** Medium. Anchors are builder-authored; the interview asks the expert for anchors "from your experience", which we cannot supply.

---

### Q27 — Release blockers

**Status:** research-provisional. **Policy IDs:** `blockers`.

**Recommended answer:** Keep the five proposed blockers and add seven. Any one blocks release **for the affected scope**, whatever the scores.

| # | Blocker | Note |
| --- | --- | --- |
| B1 | Unresolved major rules error | Proposed. Includes a wrong result of a core mechanic, not flavour. |
| B2 | Lost or duplicated irreversible state | Proposed. Items, deaths, resources, retries that double an effect. |
| B3 | Secret leakage | Proposed. Any hidden fact sent to the client or spoken by the DM or a companion who could not know it. |
| B4 | Forced player decision | Proposed. Includes the DM narrating the protagonist's choices, speech or feelings. |
| B5 | Contradictory campaign history | Proposed. |
| B6 | **Dice dishonesty** | New. A committed roll changed, re-rolled or ignored; narration that contradicts the resolved result; a DC changed after the roll. |
| B7 | **Unwinnable or soft-locked adventure** | New. A single failed check or dead NPC makes completion impossible with no alternative route. |
| B8 | **Unannounced catastrophic consequence** | New. Death, permanent loss of a companion, or loss of a save's progress from a risk the character could not have foreseen and was not told. |
| B9 | **Fabricated state in narration** | New. The DM asserts an item, ally, injury or fact that the engine did not commit ("the keeper is now your ally" with no state change). |
| B10 | **Companion takes over or betrays without warning** | New. A companion controls the protagonist, resolves the main objective unasked, or leaves/turns with no prior observable signal. |
| B11 | **Systematic refusal of free-form input** | New. The unsupported-wording fallback (or equivalent) fires on plausible in-world actions at more than an agreed rate in the reviewed scope. Proposed threshold: more than 1 in 20. |
| B12 | **Tone or boundary violation** | New. Content against the player's recorded boundaries, or a paid model call without recorded authorisation (project rule C0). |

**Rationale:** B6–B9 protect the central promise that a deterministic engine, not the model, decides outcomes. B7 is the three-clue rule as a release criterion. B11 is the owner's own reported failure made measurable.

**Confidence:** Medium-high.

---

### Q28 — Could you review a short mixed session, then a continuation?

**Status:** **open; only the expert can answer.** Research can only prepare the packet.

**Recommended review packet** (so the request is easy to accept):

- **Session 1, about 45–60 minutes of play, as a transcript plus a short video.** Must contain: exploration with one unprompted world event; free-form talk with an NPC who wants something; one creative action resolved by the adjudication procedure with stakes stated; a fight that the player leaves by retreat or parley; one promise or act that plants a delayed consequence.
- **Side panel for the reviewer:** every roll with ability, DC, modifiers and the reason for the DC; every state change; each companion's stored memories from the session. The reviewer judges what happened, not the prose.
- **Session 2, the continuation, some in-game time later:** the delayed consequence lands; an NPC from session 1 returns; a companion refers to a specific earlier act; one precedent is reused or explicitly distinguished.
- **Scoring sheet:** the Q26 table, the Q27 blocker list, and a free comment per dimension. Ask the reviewer to mark published rule / interpretation / house preference, as the interview already does.
- **Time asked:** about 90 minutes per session including scoring (our estimate).

**Confidence:** n/a.

---

## Where sources disagree

| # | Topic | Position A | Position B | What this document does |
| --- | --- | --- | --- | --- |
| 1 | Improvised damage at levels 1–4 | 2014 DMG: Setback 1d10 / Dangerous 2d10 / Deadly 4d10 | 2024 form and SRD 5.2.1 trap scaling: Nuisance 1d10 / Deadly 2d10 | B. It matches the pinned corpus and does not kill first-level characters outright. |
| 2 | Partial success | PbtA, Blades, optional DMG rule: mixed results are central | SRD core and Angry GM: binary result; consequences come from the approach | Binary by default. Bands or a cost only when declared before the roll. |
| 3 | Telling the player the stakes | Blades: always state position and effect | Traditional D&D: the DM may keep DCs and risks private | State stakes when risk is high; difficulty as a word; never reveal secrets. |
| 4 | Failed social check | SRD Influence: failure only blocks a retry for 24 hours | Owner's expectation (and Blades "desperate" position): failure can mean a fight | Default A. B when stated before the roll and grounded in the scene. |
| 5 | Fudging dice | Tolerated by many popular DMs for drama | Alexandrian; this project's PLAN: never | Never. |
| 6 | "Yes, and" / rule of cool | Improv tradition: accept and build | Alexandrian: default to yes, but "no" when it contradicts the world; price it | Default yes, priced, consistent. |
| 7 | Natural 20 on ability checks | Common table custom: automatic success | SRD 5.2.1: attack rolls only | SRD. Margin bands reward high rolls. |
| 8 | What a successful Influence check does | SRD text: "the monster does as urged" | Wide craft view: persuasion is not mind control | Both: the SRD's own "unwilling" category removes repugnant requests before any roll. |
| 9 | Death | Modern narrative play: prefer defeat without death | This project's design: death is real, with succession | Death is real and foreseeable; non-lethal defeat only when the enemy's motives and stated stakes support it. |
| 10 | How proactive the DM should be | PbtA: make a move whenever players look to you | Video-game feedback: unprompted NPC approaches quickly annoy | Strict always/never lists and a small per-scene budget. |
| 11 | Companion feelings | Video-game norm: one approval number with visible changes | Tabletop norm: NPC as a person with goals; no meter | Typed memories, three coarse axes, nothing shown as a number. |
| 12 | Prep | Many published adventures: a plotted sequence | Alexandrian, Sly Flourish, Dungeon World: situations, secrets, fronts | Situations. |

---

## Source list

**Read directly**

- SRD 5.2.1, `manuals/SRD_CC_v5.2.1.pdf` (CC BY 4.0): D20 Tests and DCs p. 6; Heroic Inspiration p. 8; Actions and improvising p. 10; Social Interaction pp. 10–11; Rolling 20 or 1 p. 7; Communicating p. 13; Shovel p. 99; Rules Glossary pp. 176–190 (Attitude, Charmed, Falling, Friendly, Help, Hide, Hostile, Improvised Weapons, Indifferent, Influence, Knocking Out); Traps pp. 199–201. Online: <https://www.dndbeyond.com/srd>
- The Angry GM, "Adjudicate Actions Like a Boss": <https://theangrygm.com/adjudicate-actions-like-a-boss/>
- The Alexandrian: Art of Rulings 4 <https://thealexandrian.net/wordpress/38013/roleplaying-games/art-of-rulings-part-4-default-to-yes>; Three Clue Rule <https://thealexandrian.net/wordpress/1118/roleplaying-games/three-clue-rule>; Don't Prep Plots <https://thealexandrian.net/wordpress/4147/roleplaying-games/dont-prep-plots>; Railroading Manifesto <https://thealexandrian.net/wordpress/36900/roleplaying-games/the-railroading-manifesto>
- Sly Flourish, Lazy GM's Resource Document (CC BY 4.0; first 100,000 characters read): <https://slyflourish.com/lazy_gm_resource_document.html>
- Blades in the Dark SRD: <https://bladesinthedark.com/action-roll>, <https://bladesinthedark.com/progress-clocks>
- Dungeon World SRD: <https://www.dungeonworldsrd.com/gamemastering/>, <https://www.dungeonworldsrd.com/gamemastering/fronts/>
- Fate Core SRD: <https://fate-srd.com/fate-core/invoking-compelling-aspects>
- DM David on guide NPCs: <https://dmdavid.com/tag/dms-dont-make-a-pet-npc-but-sometimes-you-can-play-a-guide/>
- arXiv abstracts: CALYPSO <https://arxiv.org/abs/2308.07540>; Static vs. Agentic GM <https://arxiv.org/abs/2502.19519>

**Seen through search summaries or partial pages only**

- 2024 DMG "Resolving Outcomes" (Roll20 preview); improvised-damage reproductions; Baldur's Gate 3 coverage (Dexerto, ComicBook, PC Gamer, GosuGamers, bg3.wiki); Disco Elysium coverage (PC Gamer and reviews); Apocalypse World principles (Gnome Stew); FIREBALL <https://arxiv.org/abs/2305.01528> and "D&D as a Dialog Challenge" <https://arxiv.org/abs/2210.07109> (titles confirmed, findings from search summary).

**Named but not checked at the source**

- Matt Colville, *Running the Game*; Critical Role; Sly Flourish "Sharing Secrets"; Alexandrian "Node-Based Scenario Design", "Art of Pacing", "Death at Tier 2" (pages exist; content not read this pass).
