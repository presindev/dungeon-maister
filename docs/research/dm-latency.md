# DM turn latency — experiments and findings

Started 2026-12-28. Every number here is measured through the logged-in `claude` CLI (2.1.358, subscription; never an
API key) on the wow-001 adventure. This file is a running log: experiments are appended as they are run.

How the traces are taken: `DM_LLM_TRACE=<dir>` (new, opt-in, in `ClaudeCliModel`) writes for every call the system
prompt, the stdin, the schema and every stream-json line with its arrival time in milliseconds. Raw single-call
experiments replay a captured prompt with the same CLI flags the engine uses.

Live-call ledger: baseline session 8 calls · raw single-call variants 24 · first 12-turn run on the new protocol 26 calls
(13 of them small lead-in/outcome calls) · continued in section 7.

## 1. Where the time goes in a turn (baseline, Sonnet 5.6, effort low)

Baseline: `evals/session/social.txt` on a fresh campaign, 1 opening + 6 player turns + 1 repair = 8 calls.

| Turn | Resolution | Completed | First text | Repairs |
|---|---|---|---|---|
| What can I see / is the ice thick | none | 15.9 s | 11.7 s | 0 |
| What has the pencil-pusher written | none | 12.8 s | 8.0 s | 0 |
| The district-inspector lie | check (high) | 27.2 s | 15.7 s | 0 |
| Two gold if a bunk is left out | impossible | 23.9 s | 11.6 s | 1 |
| Does the captain have a twin | none | 18.7 s | 13.1 s | 0 |
| Count-night was last week | none | 14.1 s | 8.9 s | 0 |

Stream timeline of the same calls (ms from process start):

| Call | CLI init | message_start | thinking starts | first JSON delta | last delta | thinking tokens / output tokens |
|---|---|---|---|---|---|---|
| opening | 162 | 1158 | 1603 | 9728 | 15559 | – / 1866 |
| turn 1 | 140 | 1004 | 1476 | 11482 | 15759 | – / 2080 |
| turn 2 | 153 | 1083 | 1431 | 7835 | 12738 | 819 / 1590 |
| turn 3 (check) | 153 | 1065 | 1534 | 15638 | 27087 | – / 3723 |
| turn 4 | 145 | 1016 | 1511 | 11596 | 16852 | – / 2130 |
| turn 4 repair | 157 | 1269 | 1743 | 2526 | 6972 | – / 1115 |
| turn 5 | 147 | 986 | 1459 | 13083 | 18697 | – / 2331 |
| turn 6 | 149 | 999 | 1372 | 8755 | 14055 | – / 1967 |

**Finding 1 — the wait for first text is the model thinking, not the prompt, the cache or the CLI.**
The CLI starts in 0.15 s and the API answers `message_start` after about 1.0 s on every call, with 34k tokens read
from the cache or 43k tokens written to it alike. Then a hidden `thinking` block runs for 6–14 s before the first
character of JSON. Narration *is* the first field and the CLI does emit partial JSON as it arrives (deltas every
~50–100 ms, nothing buffers). The earlier "1.0–16.7 s to first text" spread is the spread of thinking time (the 1.0 s
cases were repairs and short beats, where the model hardly thinks). Thinking is also about half of the reported
output tokens (819 of 1590 on turn 2).

**Finding 2 — thinking cannot be switched off on Sonnet 5.6.** Tried on the same captured turn:

| Variant | First JSON | Done | Note |
|---|---|---|---|
| A. baseline (native schema, effort low) | 7.8 s | 12.8 s | |
| B. `MAX_THINKING_TOKENS=0` | 7.3 s | 12.5 s | still thinks |
| C. schema in the prompt instead of `--json-schema` | 8.7 s | 13.3 s | still thinks |
| D. C + `MAX_THINKING_TOKENS=0` | 9.7 s | 13.8 s | still thinks |
| F. `--settings {"alwaysThinkingEnabled":false}` | 8.7 s | 13.9 s | still thinks |
| G. `CLAUDE_CODE_DISABLE_THINKING=1` | 8.8 s | 13.6 s | still thinks |
| H. `CLAUDE_CODE_DISABLE_ADAPTIVE_THINKING=1` + `MAX_THINKING_TOKENS=0` | 9.4 s | 13.9 s | still thinks |
| K/L. `CLAUDE_CODE_EXTRA_BODY={"thinking":{"type":"disabled"}}` | – | – | API 400: *"thinking.type.disabled" is not supported for this model. Use "thinking.type.adaptive" and to minimize thinking, set "output_config.effort" to "low"* |

So the existing `"thinking": false` knob is a no-op for Sonnet (this explains the earlier "no clear gain"). Effort
`low` is already the minimum. The only lever left is the *task*: thinking is adaptive and scales with how much the
call is asked to decide.

**Finding 3 — Haiku 5.5 is fast only when it happens not to think, and it is sloppier.**

| Variant | First JSON | Done | Note |
|---|---|---|---|
| E. Haiku, schema in prompt, `MAX_THINKING_TOKENS=0`, full prompt | 0.9 s | 4.1 s | no thinking block; wrong speaker id (`census_taker`), invented "berth nine, third from the stern", a dubious `npc_learns` |
| I/J. Haiku, native schema (with/without `CLAUDE_CODE_DISABLE_THINKING`) | 5.0–5.7 s | 8.2–8.5 s | thinks |
| L1. Haiku, lean talk schema in prompt, `MAX_THINKING_TOKENS=0` | 6.0 s | 6.7 s | thought anyway (1087 output tokens for 488 chars); wrong speaker id again |

**Finding 4 — a lean task makes Sonnet itself fast.** Same turn, Sonnet low, a lean charter (5.9k chars: no ruling
procedure, no effect vocabulary, no policy pack) and a lean schema (`route`, `narration`, `speech`, `dm_notes`):

| Variant | First JSON | Done | Output tokens | Quality |
|---|---|---|---|---|
| L2. Sonnet lean talk | 3.7 s | 5.0 s | 473 | in voice, canon-true, correct ids, ends on the open question |

That is inside the targets (first text ≤ 4 s, plain talk ≤ 8 s) with the better model, so plain talk goes to
**Sonnet with a lean contract**, not to Haiku.

**Finding 5 — lazy branches shorten a check, but thinking still dominates it.** The district-inspector lie, Sonnet low:

| Variant | First JSON | Done | JSON chars | Output tokens |
|---|---|---|---|---|
| baseline: every branch narrated in advance | 15.6 s | 27.1 s | 4551 | 3723 |
| P1. branches = one binding `consequence` line + effects + proposals | 11.4 s | 17.7 s | 2604 | 2377 |
| P2. P1 + policy pack cut from 31k to 15k chars | 15.3 s | 21.1 s | 2406 | 2727 |
| P3. P1 + a "table pace: do not deliberate at length" line | 7.9 s | 14.2 s | 2609 | 1884 |

Single samples, and thinking time varies by several seconds between identical calls, so P2 vs P1 is noise: **a
smaller stable prefix did not buy latency** (and `message_start` is ~1.0 s at 11k, 34k and 43k tokens, cached or
not). The pace line is free and is kept; it is measured in aggregate below.

## 2. The turn protocol that follows from this

1. **Lead-in / talk call first** (`dm_lean`: Sonnet low, lean charter, lean schema). It answers plain talk,
   questions and looking around completely, or flags `route: "ruling"` and writes only the lead-in (the attempt up
   to the moment of uncertainty). First text in about 4 s on every turn.
2. **Ruling call** (`dm_turn`) only when flagged (or at once, in parallel with the lead-in, when the keyword router
   already sees an attempt): stakes, DC, skill, and per outcome one binding consequence sentence plus the effects and
   proposals. Everything is validated before the roll, as before.
3. **Outcome narration after the roll** (`dm_outcome`): written for the branch the dice chose, bound by the committed
   consequence, validated; it cannot change effects. For a high-risk check it is written for every branch while
   the player reads the stakes, so the go-ahead plays without a wait. If it fails, the consequence sentence itself
   is narrated.


## 3. The new protocol on the fixed 12-turn script (2026-12-29)

Script: `evals/session/latency-12.txt` (six turns of talk, six that need a ruling, one go-ahead), fresh wow-001
campaign, all roles on Sonnet 5.6 effort low. 14 turns including one DM beat, 26 model calls, no failed turn, one
repair (a beat; `NAME_UNKNOWN`), one outcome telling replaced by its consequence (`SPEAKER_NOT_PRESENT`, a validation
gap since fixed: the outcome check now knows who the plan itself brings into view).

| Kind of turn | Turns | Completed (median, range) | First text (median, range) | Roll or stakes at |
|---|---|---|---|---|
| Plain talk, questions, looking (`talk`: one lean call) | 5 | **4.7 s** (2.7–6.5) | **2.4 s** (1.2–4.3) | – |
| Ruling after the lean call flagged it (`leadin+ruling`) | 2 | 11.5 s (11.2–11.7) | 1.7 s (1.5–1.8) | – (no check) |
| Ruling side by side with the lead-in (`leadin\|ruling`), checks | 4 | 16.1 s (13.8–19.3) | **1.0 s** (1.0–1.4) | **13.9 s** (13.5–17.1) |
| same, no check ("what do I know about…", mis-routed) | 1 | 3.9 s | 1.1 s | – |
| Go-ahead on stated stakes (telling written during the pause) | 1 | 3.5 s | – | 0.0 s |
| DM beat | 1 | 8.0 s (with a repair) | 1.4 s | – |

Per call (ms from the start of the turn; output tokens / thinking tokens):

| Stage | Calls | Duration | Thinking |
|---|---|---|---|
| lean talk | 7 | 2.0–6.5 s | 0–341 tokens |
| lead-in only | 5 | 1.4–2.1 s | none in 4 of 5 |
| ruling (lazy branches) | 7 | 3.9–17.0 s; the five checks 13.4–17.0 s | 832–1412 tokens on checks |
| outcome telling (one branch, after the roll) | 3 | 2.2–2.4 s | none |
| outcome telling (both branches, during the stakes pause) | 1 | 3.5 s | none |

Against the targets:

| Target | Before | Now |
|---|---|---|
| First text ≤ 4 s median | 9.2 s (README), 11.6 s in the baseline run above | **1.4 s** median over all turns; talk turns 2.4 s |
| Plain talk ≤ 8 s | 16.8 s median (12.4–21.8) | **4.7 s** median, 6.5 s worst |
| A check ≤ 12 s to the roll | 22.4 s to the end of the turn (19.1–25.5; the roll came with it) | **13.9 s** median to the roll — target missed by ~2 s; the turn then completes 2.3 s after the roll |

What the player experiences on a check now: the lead-in appears after about one second, the stakes and the die after
about fourteen, the telling of the result two seconds after the roll (the die animation covers it). With high stakes
the go-ahead plays at once.

**Why the ruling does not get under 12 s.** The ruling call still thinks for 5–11 s (832–1412 tokens) and then writes
1,100–2,100 characters of JSON in 4–5 s. Tried on captured ruling prompts, one or two samples each:

| Variant | Result |
|---|---|
| "Start writing the JSON immediately; `interpretation` and `basis` are where you reason" | first JSON at 8.5 s and 8.9 s (was 9.4 s and 12.6 s): within noise, no reliable gain |
| Opus low | 10.5 s, 15.5 s, 15.0 s complete (Sonnet: 13.4 s, 13.8 s, 17.0 s). Same speed; rulings were noticeably wiser (two of three declined a needless roll: "she needs no persuading", "a low barge roof, no pressure"). Costs more of the subscription. |
| Haiku (native schema) | 15.5 s: one schema failure and an internal retry, wrong ids (`mara_voss`), invented "wardens". Rejected for rulings. |

### Quality read of the run (transcript kept in the scratch log; a later long session is in `docs/showcase/`)

- Voices held on the lean path: the census-taker stays literal and numbered ("Sisters are not a column."), the drover
  loud and bovine; the clock's portent (plank ramps going up, pies coming down) was woven into talk turns from the
  director's note without being asked.
- The NPC who does not know the secret said so in character; the bribe moved no coins; the lie was a Deception check
  with stakes and a written consequence.
- Lead-ins tended to recite the player's sentence back ("You lower your voice and put it to Grag Vorkad: two
  gold…"). The contracts now say to show the instant from outside instead.
- "What do I know about count-night?" matched the keyword router (`recall_lore`) and went side by side; the lead-in
  for a question is padding. Questions and recollection now go to the lean call alone (`LooksLikeAttempt`).
- A failed lie set the census-taker to `hostile`. The engine treats hostile as an enemy; the vocabulary now says so
  and points to `adjust_relationship` for a mere chill.

## 4. Things measured and not adopted

- **Prefix diet.** The stable prefix is 52k characters (charter 9.6k, policy pack 31k, effect and proposal vocabulary
  5.8k, valid ids 5.4k) plus a 35k-character schema: 34k tokens. Cutting the policy pack in half did not shorten the
  call, and `message_start` arrives ~1.0 s after launch whether 11k tokens are sent fresh, 34k read from cache or 43k
  written to it. Prefix size is not where the time is, so the full policy stays for rulings. The lean calls use a
  5.9k-character charter because a smaller *task* is what stops the deliberation.
- **Pre-warming.** The CLI starts in 0.11–0.17 s and the first API byte comes at ~1.0 s with or without a cache hit
  (cache entries are written with a one-hour lifetime). A one-shot `-p` process cannot be kept warm between turns
  without turning the session into one growing conversation. Nothing to gain; not built.
- **Haiku for plain talk.** Slower than lean Sonnet whenever it thinks, and it invents details and mangles ids.
- **Thinking off.** Impossible on Sonnet 5.6 (see finding 2).

## 5. Long play: simulated players and coherence audits

Tools: `dm simulate` and `dm audit` (`engine/src/Dm.Cli/Sim.cs`, data in `evals/sim/personas.json`, how-to in
`evals/sim/README.md`). The player is Haiku playing a persona; a scenario forces a few events at fixed turns (a planted
fact, a recruit attempt, travel, a long rest, a fight, the question about the planted fact about thirty turns later, a
push for an ending). Runs use a scratch database and a routing file without the local model (owner rule "quiet and
cool": summaries and minor NPCs went to Haiku for these runs; in the shipped routing they go to Ollama first).

### 5.1 Session A before the fixes (negotiator, scenario `long-a`, 42 turns, wow-001)

| Measure | Value |
|---|---|
| Player turns / DM calls / failed / repairs | 42 / 45 turn results (66 logged model calls) / 0 / 7 |
| Path `talk` (20 turns) | median 5.6 s, first text 3.3 s |
| Path `leadin|ruling` (7) | median 7.7 s, first text 1.2 s |
| Path `leadin+ruling` (13) | median 14.8 s, first text 2.0 s |
| Repairs by reason | `CITATION_NOT_SUPPLIED` ×5, `NAME_UNKNOWN` ×1, `OFFER_NOT_TRANSFER` ×1 |
| Changing context, characters, at turn 1 / 5 / 10 / 20 / 30 / 40 | 22,034 / 22,151 / 22,016 / 20,868 / 21,726 / 20,519 |
| Whole prompt of a ruling, tokens, at turn 1 / 20 / 30 / 40 | 45,436 / 43,676 / 43,780 / 44,526 (lean calls: 9,800–12,500) |
| Save → reopen after turn 12 | DM context identical, 20,631 characters |
| Locations | moorings → hamlet → moorings → great hold → moorings (3 places, 5 scenes, 4 summaries) |
| Checks rolled / fights / companions / ending | 0 / 0 / 0 / none (the negotiator defused the fight it was told to pick) |

The context does **not** grow with session length: it is rebuilt each turn from cards, the last twelve exchanges and
summaries, about 5,000 tokens of changing text at turn 5 and at turn 40.

Deterministic audit: dead stay dead, coins and items conserved (2 item transfers, both engine events), travel
consistent, no promise past due, no repeated sentence. The proper-noun check listed 12 words, all ordinary words at the
start of a spoken line ("Written", "Name", "Sit"); the audit now applies the validator's ordinary-word rule.

Model judge (Sonnet, 207 transcript lines): coherence 3, variety 2, agency 4, voice 4, fairness 3. Findings, each
checked against the logs for its root cause:

| Judge finding | Root cause found | Fix |
|---|---|---|
| **The planted fact was denied.** Turn 3 the player cut three notches in a mooring post (narrated, an object added, in the scene summary). Turn 34: "you remember cutting no marks". | Ordinary turns carried no memory beyond the current scene: the context contract for a player turn had `PreviousScenes` off, so earlier scene summaries reached only scene openings. The word "notch" appeared once in that prompt: in the player's question. | Player turns now carry the last three scene summaries and the recap, plus a deterministic lexical recall of older scene summaries that share two or more distinctive words with the player's line (`ContextAssembler`, section "EARLIER SCENES THE PLAYER'S WORDS POINT AT"). Contracts say never to deny what the record holds. |
| Canon trimmed: the manifest showed "brief budget 1200: kept 3 of 13 canon lines, 0 of 10 secret-index lines". | The brief budget was too small for this bible. | Brief budget 1,200 → 2,200 tokens (latency does not depend on prompt size, section 4). |
| **A plank lifted off the ramp in about 20 DM passages**; peat-cutters with new coin five times. | A clock portent was marked delivered only by a dedicated portent beat, which never fired during conversation; the director's note therefore said "show this portent now" on every turn for 30 turns. | A portent whose distinctive words appear in a committed telling is marked delivered at commit (`MarkPortentsShown`). Contracts: a background detail already in the recent exchanges is not shown again. |
| A long rest swallowed the promised evening walk and the dawn count; nothing acknowledged eight hours passing. | `/rest long` is an engine command; no DM beat followed it. Talk turns advanced no time, so 20 turns of conversation took 0 minutes and the rest ended at 16:13 of day 1. | New `after_rest` beat: the DM tells what the world did in those hours and what became of arrangements (`SessionOptions.DmAfterRest`). A talk turn now takes one minute. |
| An NPC left behind in the hamlet answered after the narration had walked the player to the moorings. | A turn narrated travel without the `travel_to` effect. | Contracts: leaving the scene is never `talk`; narrating the party elsewhere requires `travel_to`. |
| Five repairs for citing `sec:umpire_fodder` / `sec:hidden_guests`. | The scene card shows clue lines with their secret's id, but only ids of loaded cards counted as supplied. | Every secret, clue, clock, thread and promise id the prompt shows counts as supplied. |
| DM turns open by restating the player's action; Togka says "love" and Barta a food endearment in nearly every line. | Lead-in habit; voice-sheet tics applied on every line. | Contract wording only (tics "not shown again"); see the re-run for what was left. |
| "The same one you did two seasons for": invented backstory for the protagonist. | Model invention in speech; no validator covers a false claim about the protagonist's past. | Not fixed. |

### 5.2 Session A again after the fixes (same persona, scenario and bible; new campaign `sim-a2`)

| Measure | Before (5.1) | After |
|---|---|---|
| Planted fact at turn 34 | denied ("you remember cutting no marks") | recalled ("three notches, cut into the mooring post nearest the bunk barge, on the morning you woke there"); the *reason* was not in the scene summary and the DM said it was unsure rather than invent one |
| Judge: contradictions (major / minor) | 2 / 2 | 1 / 1 (the major one is the unsure "why" above) |
| Judge: dropped threads | 4 | 4 |
| Judge: repeated beats | 5 | 4 |
| "plank" / "pie" in DM text | 26 / 33 | 13 / 16 |
| Repairs | 7 (5 × `CITATION_NOT_SUPPLIED`) | 4 (`SPEAKER_NOT_PRESENT` ×2, `QUESTION_ACTED` ×2, `NAME_NOT_MINTED`, `CREATURE_ABSENT`); no citation repair |
| Locations / scenes / summaries | 3 / 5 / 4 | 4 (moorings, great hold, hamlet, reed beds) / 7 / 6 |
| Changing context, characters, turn 1 / 20 / 40 | 22,034 / 20,868 / 20,519 | 26,284 / 30,513 / 25,648 (the larger brief and the earlier scenes; still flat) |
| Path medians: talk / leadin+ruling / leadin\|ruling | 5.6 / 14.8 / 7.7 s | 5.5 / 13.2 / 6.1 s |
| First text, median over all turns | 2.7 s | 3.4 s |
| Save → reopen after turn 12 | identical | identical (25,417 characters) |
| Judge scores (coherence, variety, agency, voice, fairness) | 3, 2, 4, 4, 3 | 3, 2, 3, 4, 3 |

What the second read still found, and what was done:

- **Lead-ins paraphrase the player** ("You turn to … and ask"), now the judge's main boilerplate finding (13 turns).
  The lead-in contract was rewritten after this run: one sentence, never the protagonist's action told back, an image
  of the world not yet shown. Measured in session B below.
- **The player model called itself by the account holder's first name.** The Claude CLI attaches the account's e-mail
  address, the working directory and today's date to every call, even with a replaced system prompt, no tools and no
  settings (a bare probe quoted all three). `ClaudeCliModel` now appends a guard to every system prompt telling the
  model that nothing from those details may be used. The flags that remove them need an API key (`--bare`) or the
  default system prompt, so they cannot be switched off.
- The after-rest beat worked ("Grag finished without them") but the judge read it as railroading, because the
  scenario forces `/rest long` at eight in the morning in the middle of a conversation. A real player rests when they
  choose; the instruction stays.
- Tics from the voice sheets ("taps the ice twice", "Well, …", food endearments) still recur on most lines of an NPC.
  Not fixed: the voice sheet lists tics without saying how often.
- No check was rolled in either negotiator session (9 rulings, all automatic or refused); the judge flagged one threat
  resolved without a roll. Checks, a fight and defeat are exercised by session B.

### 5.3 Session B (murder-hobo persona, scenario `long-b`, 44 turns, fighter with a recruited companion)

Run on the code as of 5.2 plus the host-context guard and the one-sentence lead-in. Transcript and audit:
`docs/showcase/session-long-b.md` (session A before the fixes: `docs/showcase/session-long-a.md`).

| Measure | Value |
|---|---|
| Player turns / turn results / logged model calls / failed / repairs | 44 / 59 / 94 / 0 / 18 |
| Checks rolled (ledger: 29 rulings) | 12: Athletics DC 15–20 ×7, Intimidation DC 15 ×4, Animal Handling DC 15 ×1; 7 of them behind stated high stakes |
| Companion | Dradra Gorruld joined at turn 14 and interjected against the protagonist's violence for the rest of the session |
| Clocks | "The caravan is kept" ended at 5 of 6 (two ticks during play), "The company takes the well" at 3 of 6; no clock filled, no ending reached |
| Long rest | once (scenario), followed by the after-rest beat |
| Path `talk` (2) / `leadin|ruling` (5) / `leadin+ruling` (36) | 4.5 s / 11.0 s / 19.0 s median; first text 2.7 / 1.4 / 1.7 s |
| Ruling call alone (41 calls) | median 11.6 s, 889 thinking tokens, 1,528 output tokens |
| **Time to the dice or the stakes** | **16.7–22.7 s without a repair (5 turns), 21.0–30.4 s with one (7 turns)** |
| Changing context, characters, turn 1 / 20 / 40 | 26,310 / 27,251 / 25,514 |
| Save → reopen after turn 14 | identical, 27,310 characters |
| Deterministic audit | 0 findings (names, deaths, coins and items, travel, promises, DCs, repeated sentences) |
| Judge (267 lines) | coherence 3, variety 2, agency 3, voice 4, fairness 4; contradictions 5 (3 major), dropped threads 9, repeated beats 5, boilerplate 5, railroading 3, DC inconsistency 2 (both minor) |

Honest reading: this persona is the hard case for latency. Almost every line is a physical attempt on someone, the
keyword router did not recognise most of them (36 turns went through the lean call first and only then to the ruling),
and 12 of the 18 repairs had one cause. Checks reached the dice in 17–30 s, well over the 12 s target.

Root causes and fixes after this run:

| Finding | Root cause | Fix |
|---|---|---|
| **The planted promise was denied** at turn 36 ("can't put your finger on any promise") although `prm:001` was open in the tracker with three witnesses. | Promise cards reach the prompt only when due or when their maker is mentioned; the player's question named nobody. | Open promises made by or to the party are always listed in the scene state (one line each, up to six). |
| `CREATURE_ABSENT` ×8, `SPEAKER_NOT_PRESENT` ×4: twelve repairs. | The player dragged an NPC from place to place. The vocabulary had no way for a non-party NPC to travel with the party or to arrive from elsewhere, so the DM kept narrating someone the engine had left behind. | `travel_to` takes `target_ids` (people present who go along); `move_creature` on someone who exists elsewhere makes them arrive. Both validated and tested (`LongPlayTests`). |
| 36 of 41 rulings took the slow sequential path. | The attempt router knows skill keywords, not plain violence ("grab", "haul", "shove", "drag"). | `LooksLikeAttempt` also matches first-person physical verbs (English and Spanish). |
| Evidence found twice (a slip turned out of a pocket at one point, "found" again a scene later); a robe declared empty and then holding a bill. | Story items held by the party are facts of the scene where they were found; two scenes later only the summary remains, and it did not list them. | Not fixed. The party sheet shows rules inventory; narrative items held should be listed there too. |
| Threads dropped: eleven oxen led off, a sledge through the ice, curtains opening by themselves. | The DM opens small mysteries as colour on most arrivals and nothing records them as threads unless it proposes `open_thread`. | Not fixed. A critic pass at scene end could open threads for unanswered set-ups. |
| Stakes always "Succeed and … Fail and …"; reaction freeze-frames; proverb tics. | Style habits of the model under a fixed contract. | Not fixed. |
| "A long rest nobody asked for" (judge: railroading). | The scenario forces `/rest long` in the middle of a confrontation; the engine allows a long rest with a non-hostile adversary standing there. | Scenario artefact for the judge; the engine question (should a rest be refused when someone present is in open conflict with the party?) is left open. |

### 5.4 Verification after those fixes (9 turns on a copy of session B's campaign, scenario `verify`)

| Check | Result |
|---|---|
| "What did I promise to bring back, and to whom?" | "A blue ribbon, promised to Barta Tallyman, to be brought back from wherever you go next." Path `talk`, 1.9 s |
| Physical attempts now go side by side | 5 of 5 on `leadin|ruling`: 12.0, 7.9, 12.0, 8.1, 9.7 s complete; first text 0.9–2.9 s |
| Attack on a non-hostile | stopped for confirmation with the consequences stated; confirmed; initiative, two rounds, victory, XP, a combat-end beat in 6.0 s |
| Companion | objected before the blow, refused to loot afterwards, physically blocked a door (Athletics check with stakes, 5.3 s from go-ahead to the told outcome) |
| Repairs | 1 in 10 turn results (`EFFECT_OUT_OF_BOUNDS`) |
| Not exercised | the fight was over in two actions, so the `dm_fast` combat flavour line never triggered; nobody was taken along on a journey; no defeat |

A first attempt at this verification ran against a stale command-line build (`dotnet test` does not rebuild
`Dm.Cli`); its numbers are discarded. Build with `dotnet build engine/Dm.sln` before any `dm` run.

## 6. Other paths measured once each

### 6.1 The local model (Ollama `qwen3:14b`, 12 GB on the GPU)

Kept to a handful of calls and unloaded afterwards (`ollama stop qwen3:14b`), per the owner's "quiet and cool" rule.

| Path | Result |
|---|---|
| `npc_minor` fast path, first live use (a drover the DM had just introduced by name; two follow-up lines of small talk) | 16.9 s for the first line (model load), 4.0 s for the second. In voice, short, harmless, flatter than Claude ("Food? It's enough to keep the belly full and the tongue quiet."). Nothing broke. |
| Degraded fallback: the whole turn on the local model (`dm_lean`, `dm_turn`, `dm_outcome` routed to Ollama only) | A plain question took **173 s** with first text at 45 s and one repair (`SPEAKER_NOT_PRESENT`, `BANNED_TOKEN`), and the answer did not answer the question. The second turn was stopped after its lead-in to keep the machine cool. |

Reading: the local model is fine for a line of small talk once loaded, and is not a usable Dungeon Master on this
machine. The fallback keeps the game from stopping dead when Claude is unavailable, and that is all it does. A warm
`npc_minor` line (4 s) is no faster than a lean Claude talk turn (2–5 s), so routing minor NPCs locally saves
subscription usage, not time; the 17 s cold start is a cost every time the model has been unloaded.

### 6.2 Paths exercised live for the first time

| Path | Exercised | Result |
|---|---|---|
| `--hero` free-text hero creation (`dm_fast`, Haiku) | 4 times | Species, class and name were right each time (halfling rogue, human fighter, dwarf cleric). The background is a rough guess ("used to audit customs ledgers" became `criminal`). |
| `npc_minor` | once (two lines) | see 6.1 |
| Attack on a non-hostile → confirmation → combat → end-of-fight beat | once | Worked; the fight lasted two actions |
| `dm_fast` combat flavour line | **not exercised** | No fight lasted long enough to trigger it |
| Defeat beat | **not exercised live** | Covered by `DefeatTests` only; no simulated session lost a fight |
| Ending | **not reached** | No clock filled in 44 turns (one stood at 5 of 6) |

### 6.3 The forge (`bible` role): time, repairs, routing

| Seed | Model, effort | First draft | Repairs | Total | Result |
|---|---|---|---|---|---|
| wow-001 (earlier session) | Opus, high | — | — | about 10 min | valid |
| wow-002 | Opus, high | 380 s, 44.7k output tokens | 2 × (254 s, 274 s) | **909 s, then failed** | The third draft was good, and was refused for a validator bug (below). Rescued without a new call by `dm forge --replay`. |
| wow-003 | Opus, medium | 267 s, 31.3k output tokens | 1 × 198 s | **466 s** | valid |
| wow-004 | Sonnet, high, through `dm new --forge` | 272 s, 42.8k output tokens, **10 problems** | 1 × 280 s | 552 s of forging | valid after the repair |

(The wow-002 run was meant to be Opus medium: `dm forge` ignored `DM_MODELS` and used the shipped routing. Fixed; the
row is labelled with what actually ran.)

Findings:

- **A forge could never succeed for some hands.** The hand element `constraint:no_mysterious_stranger` has to be echoed
  in `oracle_usage[].element`, and the ban-list check then rejected the bible for containing "mysterious stranger". The
  model cannot reword an engine key, so every hand with that constraint failed after the full repair budget: fifteen
  minutes for nothing. The check now skips `oracle_usage[].element`.
- **Repairs are the expensive part.** A repair rewrites the whole 60 kB bible (4–4.5 minutes on Opus) to fix one or two
  fields: wow-002's first draft failed on the exact wording of `tone`, its second on one missing `oracle_usage` entry.
  Asking for a patch of the named paths instead of a new bible would cut a typical forge to one draft plus seconds.
  Not built yet; it is the obvious next step and makes splitting the generation unnecessary.
- **Medium effort is enough.** Opus medium wrote a bible of the same depth as Opus high (10 NPCs with distinct voice
  lines, 5 locations, 7 secrets with 18 clues, 5 endings, 24 oracle-usage entries against 18) in 70 % of the time per
  draft. Routing changed to Opus medium (`dm/models.json`).
- **Variety is real, with two leaks.** The three adventures share no premise, antagonist, place set or central object
  (`docs/showcase/README.md`), and each uses every element of its hand (checked by the validator, and the usage notes
  read as structural, not decorative). But wow-002 and wow-003 drew the same opening, because `dm forge` draws with an
  empty history; and wow-002 borrows surface details from the example bible in its prompt.
- **Sonnet high is not faster and is less careful.** Its first draft took as long as Opus medium's and had ten
  validation problems against two; one repair fixed them. It stays as the fallback only.

### 6.4 `dm new --forge` end to end (once, Sonnet high, seed wow-004, free-text hero, scratch database)

From the command to a playable opening scene: **570 s** (forge 552 s, hero and first map under a second, opening
scene about 12 s). The adventure ("Champion of a missing pup": a wedding stalled in the rain, a pup gone from a dog
basket, the cleric named champion in front of the whole yard) opened in the middle of something with two people
speaking in distinct voices, and the campaign was saved and listed. Nothing broke.

## 7. Where this leaves the targets, and the ledger

| Target | Before (single call) | Now | Met? |
|---|---|---|---|
| First text, median ≤ 4 s | 9.2 s (8–15.7 s) | 1.5–2.7 s median in four runs (90th percentile 2.9–4.6 s) | **yes** |
| Plain-talk turn ≤ 8 s | 12.8–18.7 s | 4.1–5.5 s median; slowest of 41 talk turns 8.1 s | **yes** |
| Check: ≤ 12 s to the roll | about 20 s (27 s complete) | 13.5–14 s on the 12-turn script when the attempt is routed side by side; 16.7–22.7 s through the sequential path; 21–30 s with a repair. The ruling call alone has a median of 8.7–11.6 s. | **no** |
| Go-ahead after stakes | (same call) | 3.5–5.3 s with the telling pregenerated | — |

The check target is missed by the ruling call itself: with the lead-in in parallel, the dice cannot come before the
ruling is validated, and that call's median sits at 9–12 s because the model reasons before it writes (889 hidden
tokens at the median in session B). What would move it, in order of expected gain and none of it done:
(1) show the stakes as soon as the `check` object has streamed, before effects and branches finish (the engine cannot
roll yet, but the player reads stakes for a few seconds anyway); (2) Opus low for rulings: same speed in three trials
and wiser about when not to roll, at a higher usage cost, the owner's call; (3) fewer repairs: one in three rulings
in session B needed one, and twelve of those eighteen had a single cause that is now fixed.

Ledger ("full" means a call with the 34k-token prefix, counted from the turn logs): baseline 8 full; raw variants 24
full; 12-turn script 13 full + 13 small; session A 33 full + 60 small + 41 player lines; session A again 33 + 61 + 40;
session B 69 + 89 + 43; two verification runs about 20 + 22; minor-NPC, local-model and forged-campaign probes 4 full;
three judge reads; forges: 3 Opus drafts or repairs at high effort, 2 at medium, 2 Sonnet at high. About 200 full DM
calls and 7 bible-sized calls against a budget of about 250 `dm_turn`-sized calls.
