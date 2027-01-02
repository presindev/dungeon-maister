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
| *Second pass (section 8)*: check ≤ 12 s to the roll | 13.9 s median on the twelve-attempt script, 2 of 9 under 12 s | **9.8 s median, 8 of 11 under 12 s** on the same script (stakes on screen at 6.8 s); in free play the sequential path still takes 13–14 s (session B again: 13.5 s median of 4) | **mostly** |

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

Second pass (budget about 200 DM-sized calls and 3 forges): two runs of the twelve-attempt script (31 rulings, 24
lean calls), 20 replayed rulings (Opus against Sonnet, checklist against none), session A again (20 rulings, 37 lean,
5 openings), session B again (28 rulings, 42 lean, 3 openings; then 13 turns lost to the usage limit), the driven
fight twice (10 rulings, 4 lean, 1 fast), two judge reads, one bible draft and one bible repair. About 110 ruling-sized
calls, 110 small ones and one forge.

## 8. Second pass: the check under 12 seconds (2026-12-29)

Scenario `rolls` (`evals/sim/personas.json`): twelve typed attempts whose outcome is uncertain, on a fresh wow-001
campaign, so that most turns end at the dice. Numbers are from the turn log (`roll_at_ms`, `stakes_shown_ms`, stage
timings) and from the timed streams kept by `DM_LLM_TRACE`.

### 8.1 Before: where a check's time went

First run, with the protocol of section 3 plus the stakes draft of 8.2 (Sonnet low for every stage):

| | n | median | range |
|---|---|---|---|
| Ruling call, first output token (the hidden reasoning before it) | 16 | 6.9 s | 4.5–10.2 s |
| Ruling call, stakes sentence complete in the stream | 10 | 9.8 s | 7.7–12.3 s |
| Ruling call, complete (checks only) | 10 | 12.4 s | 10.0–14.6 s |
| Turn: stakes first on screen | 9 | 10.4 s | 7.8–16.3 s |
| Turn: the roll | 9 | 13.9 s | 10.1–18.5 s (2 of 9 under 12 s) |

Nine of twelve attempts rolled (one was impossible, two succeeded without a roll). Five of the nine went side by
side with the lead-in (10.1–14.4 s to the roll); four went one after the other (16.8–18.5 s) because the keyword
router did not see a lie, a threat, a plea or a careful walk as an attempt. One ruling was repaired (a second call
of 4.7 s: a repair call reasons for one second, not seven).

### 8.2 What changed

1. **The decision comes first in the ruling.** The lazy schema now starts with `resolution` and `check`, and inside
   the check `actor_id, ability, skill, dc, advantage, risk, stakes` come before the reasons and the branches.
2. **The stakes are shown while the consequences are still being written.** As soon as the stakes sentence has
   streamed (with a party member, an ability and a difficulty on the ladder in front of it), the engine emits
   `TurnUpdateKind.StakesDraft` with a `CheckInfo`. It is a draft: nothing is rolled on it, the validated
   `StakesOffered`/`CheckRolling` replaces it, a `NarrationReset` withdraws it. In the run above it came 2.1–2.9 s
   before the roll (7 s before, on the repaired turn). `TurnResult.StakesShownMs` records it.
3. **The ruling is told to decide as it writes.** The six-point "check before you answer" list at the end of
   `dm/tasks/dm_turn.md` was an invitation to reason through every point before the first token. Replaced by: "Answer
   at once. Do not think the turn over before writing: decide as you write, in the order of the schema… The engine
   checks ids, holders and names afterwards and will ask again if something is off." Eight of the same prompts
   replayed with only that paragraph changed (same model, same effort, same schema):

   | Sonnet low, same 8 prompts | first output | stakes complete | call complete (checks) | output tokens |
   |---|---|---|---|---|
   | with the checklist | 6.9 s median | 9.8 s | 12.4 s (max 14.6 s) | 1462 |
   | decide as you write | 4.6 s | 6.8 s | 8.6 s (max 11.6 s) | 1069 |

   Same abilities and nearly the same difficulties (one DC 15 became 20 for the lie to an official; one impossible
   action became a question to the player). The validators are unchanged, so what the checklist guarded is still
   guarded; the cost to watch is the repair rate (8.4).
4. **The router sees more attempts.** Trying ("I try to", "intento"), working on someone (lying, bluffing,
   convincing, talking someone into, threatening, staring down, haggling), and moving with risk (climb, jump, sneak,
   creep) now start the ruling beside the lead-in, in the first person only; questions about the same verbs do not
   ("Is he lying to me?").

### 8.3 Opus low against Sonnet low for the ruling (12 prompts each, identical prompts and schema)

| | first output | stakes complete | call complete, all | call complete, checks | under 12 s (checks) |
|---|---|---|---|---|---|
| Sonnet low (16 calls, 10 checks) | 6.9 s | 9.8 s | 11.5 s | 12.4 s | 3 of 10 |
| Opus low (12 calls, 8 checks) | 7.0 s | 10.3 s | 12.6 s | 14.1 s | 0 of 8 |

Opus reasons as long and writes more slowly. Its rulings differ in judgement, not in kind: it refused the letter that
the protagonist does not carry (Sonnet let it be hidden in a boot), let the washing-line post be climbed without a
roll, and asked for a roll on the frosted deck where Sonnet gave the jump for free; its difficulties moved both ways
(DC 20 for lying to the official, DC 10 to borrow the lamp). **Routing stays Sonnet low**: Opus is not faster, and the
one thing it did better (noticing an object that is not there) is now a rule the engine enforces (section 9, story
objects on record).

### 8.4 After: the same twelve attempts again

| | first run (8.1) | after 8.2 |
|---|---|---|
| Attempts routed side by side with the lead-in | 8 of 12 (5 of the 9 that rolled) | 11 of 12 |
| Checks rolled | 9 | 11 |
| Ruling call, first output token | 6.9 s median | 3.9 s |
| Ruling call complete (checks) | 12.4 s median, max 14.6 s | 8.4 s median, max 12.9 s |
| **Stakes first on screen** | 10.4 s median | **6.8 s** (3.3–10.2 s) |
| **The roll (or the stakes pause)** | 13.9 s median, 2 of 9 under 12 s | **9.8 s median, 8 of 11 under 12 s** (5.8–20.9 s) |
| Whole turn (all twelve) | 8.3–20.9 s, median 13.6 s | 5.8–15.2 s and one of 22.7 s, median 11.9 s |
| Rulings repaired | 1 of 12 | 2 of 13 |

The three checks over 12 s: one on the sequential path (12.2 s: "I stare down the loudest drover" did not match the
router's pattern; fixed), one that reasoned for 7.6 s anyway (12.9 s), and one repair (20.9 s). Several rulings now
report **no hidden reasoning at all** (`thinking_tokens: 0`, complete in 5.7–6.8 s); the slow ones still think for
about 700 tokens. The two repairs: `NAME_NOT_MINTED` for a story object called "Loreva's lamp" (a false positive:
the name in it is a known character; fixed, with a test) and a real `SECRET_LEAK` (a consequence stated a DM-only
truth about the ice). Neither is something the removed checklist asked about.

The wording of stakes changed in the same run, because each ruling is now told how to word them (section 9): of
eleven stakes none uses "Succeed and… Fail and…" (in 8.1 four of ten used those words and all ten the same shape,
"Do it and… Slip and…"); they now read "Either Grag Vorkad shuts his
book on this barge for the morning, or he hears a tale about the river office and starts counting it more closely",
"A clean climb puts the whole row of barges under your eye. A slip brings you down among the stiff laundry".

**Target:** met at the median and for eight checks in eleven; not met at the tail. What is left is the repair
(a second call of 4.6–8 s), the occasional ruling that reasons at length, and attempts the router does not see.

## 9. Second pass: the causes the judges named (variety 2/5, coherence 3/5)

Each cause got a mechanism in the engine, not only a sentence in the prompt (tests: `Director/VarietyTests.cs`).

| Cause named by the judge (section 5) | Mechanism | Where |
|---|---|---|
| Things shown as colour raise a question and are never mentioned again (the sledge through the ice, the bunk curtains that open by themselves) | **A set-up ledger.** A set-up is a thread of type `loose_end`. The DM records one when it shows something unexplained (`open_thread` in a ruling; the field `loose_end` in a talk answer) and closes it when it is paid off or laid to rest (`close_thread`; `settled` in a talk answer). The director's note lists the open ones with their age in turns on every call. At three open, or when the oldest has waited seven turns, the beat due becomes `pay_off` ("bring it back now — let it turn out to matter, or lay it to rest in plain sight… Open nothing new"). No more than four are ever open: a fifth is not recorded. | `ThreadTypes`, `Trackers.OpenLooseEnds`, `DramaManager.BuildNote`, `TurnDirector.AddLedger`, `CanonWriter` |
| An object found in one scene is "found" again later (the hay-sale slip) | **Objects on record.** Every story object the party knows of is listed in every prompt with its holder ("lying here", "with Dollock [npc:…]"). A story object can now be left in the scene (`give_item` with `to_id: "scene"`), so something dropped is on record where it fell. A new object whose name reads as one already on record is refused (`ITEM_DUPLICATE`, with the holder named in the repair instruction). The charter says what must be recorded. | `TurnDirector.StoryObjects`, `EffectOps.SameStoryItem`, `dm/charter/dm-core.md` |
| A voice tic on nearly every line | **Tics are rationed by the engine.** A character's card carries one tic on one turn in three, a different one each time ("habit (may show once this turn, lightly)"); on the other turns the card says "no verbal habit or mannerism this turn" and does not name them, so the model cannot reach for them. The brief card used to carry the first tic on every turn. | `CardRenderer.TicNow` |
| The same tic, taught by the character's own lines (2026-12-30: "Let it be noted" opened six of a reeve's lines although the card hid the habit) | **Worn-out openers.** When two of somebody's last four lines start with the same three words, the card names that opener as off limits and drops the habit and the sample line; the exchanges shown to the DM leave the opener out (the record keeps it). Replayed live over three turns: the phrase did not come back and the numbered, official voice stayed. | `Transcript.WornOpener`, `Transcript.RenderFresh`, `CardRenderer` |
| No die in 32 turns although the player bribed, threatened and pried (session D, 2026-12-30) | **The question is put.** When the player's words may be working on somebody (an offer, a threat, pressure, a lie) the engine says so beside them; after eight turns without a die it asks for a roll on a true step. Whether and what stays the DM's ruling. Replayed live: the threat and the bribe became checks with stakes (one brought a secret out, one failed and cost something); a plain question stayed free. | `TurnDirector.WorksOnSomebody`, `DramaState.LastRollTurn` |
| The cure overshot: 8 checks in 23 turns, courteous questions rolled for at DC 15, the same thing asked and failed three times (session E) | **A bug and two rules.** The last roll was never recorded, so from turn 8 on the DM was always told to roll; now recorded for checks and fights. A question wrapped in a courteous sentence is put only after a real dry spell, and never pressed. What somebody refused today is listed beside the input (SRD Influence: 24 hours before urging the same way again). | `DramaManager.Observe`, `TurnDirector.RefusedToday` |
| Every miss is shouted across the square; one lamp in every telling; every DC 15 (session E) | **Costs, props and DCs are named.** The ruling is shown what the last misses cost and asked for another kind; told when four DCs running were equal; precedents bind only the same request to the same person. Words in 3 of the last 8 tellings (the scene's own names and the player's words excepted) are listed as already shown. Two short, one-sided stakes wordings added. Live: DC 20, 15 and 10 in three turns, three kinds of cost; one miss was still shouted. | `TurnDirector.FreshCosts`, `Transcript.WornThings` |
| "X answers while doing a chore" before every reply | **Bare answers.** When two of the last three tellings were only the business of whoever speaks next (they say how somebody answers, or open with the speaker's name), the next prompt asks for the spoken words alone. | `TurnDirector.FramedReplies` |
| Stakes always "Succeed and… Fail and…" | **Six ways of saying the stakes, taken in turn**, named in the last lines of each ruling prompt ("a plain either/or about the world", "from the other side: what the person opposed will do if this works…"), and the formula is ruled out by name. | `TurnDirector.StakesForms` |
| Scenes all feel alike | **Texture rotation.** When the beat due leaves room (raise the stakes, breather, quiet beat, surface a clue), the director's note asks for one texture for this stretch — reveal, complication, character, humour, danger, choice — and moves on every two turns; danger only where a new threat is allowed, complication and choice not while tension fades. | `DramaManager.Textures` |
| Lead-ins tell the player's words back | Prompt rewritten in the first pass; now counted by the audit (a lead-in whose content words are mostly the player's). | `dm audit`, "Style numbers" |
| The same gesture as the reaction shot (a crooked little finger, four times) | Prompt only: "Do not reuse the gesture, image or turn of phrase a character showed in RECENT EXCHANGES". | `dm/tasks/talk.md` |

`dm audit` prints these as **style numbers** (not findings): stakes worded with the formula, time to the roll, echoed
lead-ins, set-ups recorded / closed / still open, story objects and holders.

### 9.1 The same two sessions again (same personas, scenarios, bible and hero names; new campaigns)

| | Session A, negotiator (5.2) | A again | Session B, murder-hobo (5.3) | B again |
|---|---|---|---|---|
| Turns played | 40 | 40 | 44 | 31 (turns 32–44 failed: the subscription's five-hour limit was reached) |
| Judge: coherence / variety / agency / voice / fairness | 3 / 2 / 3 / 4 / 3 | **3 / 3 / 4 / 5 / 4** | 3 / 2 / 3 / 4 / 4 | **2 / 2 / 3 / 4 / 3** |
| Repairs | 4 | 7 | 18 | 3 |
| Ruling call, median (hidden reasoning tokens, median) | 10.1 s (674) | 7.0 s (314) | 11.6 s (889) | 8.1 s (443) |
| Talk turn, median / first text | 5.5 s / 3.6 s | 6.1 s / 4.0 s | — | 6.4 s / 4.6 s (3 turns) |
| Checks: time to the roll or the stakes | — | no checks in 40 turns | 16.7–22.7 s | 13.5 s median of 4 (stakes shown 10.3 s), 1 under 12 s |
| Stakes worded with the formula | most | — | most | 0 of 4 |
| Set-ups recorded / closed / open at the end | not tracked | 0 (run before the field was made mandatory) | not tracked | 7 / 4 / 3 |
| Context after a save and reload | identical | identical | identical | identical |

**One session went up a point on three scores; the other went down a point on two. The second pass did not move the
judge's coherence and variety scores in a way two sessions can show.** What the judges said, checked against the
transcripts:

- *Session A again.* Voices "excellent" (5). Majors: the lead drover speaks a line as the party goes down into the
  hold and is then said not to be there (true: her line is shown after the arrival narration of the same plan); an
  NPC gives the shortfall as twenty-two where the adventure's numbers make it eleven (true, the model's arithmetic);
  the ramps being taken up plank by plank are never returned to (true: that is a clock portent, shown and left);
  "consecutive DM paragraphs narrate the same pause or gesture twice before the NPC answers" (true: the lead-in and
  the ruling each wrote a beat-before-the-answer). The planted fact: the count of notches was recalled correctly
  thirty turns later, the reason was not, because the scene summary had kept "carved three notches" and dropped "to
  find the spot again"; the DM said the protagonist could not recall why, which is the rule working on a lossy
  summary. No set-up was recorded: in that run the talk schema's `loose_end` was optional and the model never filled it.
- *Session B again.* Majors: eleven oxen are led away and are later all present (true); a drover who refused all help
  after a failed roll helps freely a few turns later (true: the consequence of a roll was nowhere in the prompt once
  the exchange scrolled out); "almost every player turn first gets a one-line freeze-frame of the same shape (a hand,
  finger or pencil stops or tightens), followed by a second message that often restates it" (true, twenty turns
  listed: this is the lead-in call, whose own task text suggested "the listener's hands or face before they
  answer"); one captain's crooked little finger as the reaction five times (true: an appearance detail on her card);
  an eight-hour rest "he never asked for" (the scenario's scripted `/rest long`, not the DM). The ledger worked as
  built: the DM opened three loose ends itself (why heads turn at the family name; new halters waiting for the oxen;
  a pie left for the captain) and closed each within 2–14 turns with a real answer; four more came from the scene
  summaries' open points, one of them closed and one advanced. The judge's remaining dropped thread, the ramp planks,
  is again a portent.

### 9.2 Fixed after reading those two (tests added; not yet seen by a judge)

- `loose_end` is now a **required** field of every non-combat answer (empty when there is none), and what a scene
  summary lists under `open_points` becomes a loose end if no thread or promise already covers it (`Trackers.SameMatter`).
- **What a roll settled stays in the prompt**: the consequence of each check's outcome is stored with the ruling
  (`RulingRecord.Consequence`) and the last four are shown as "What recent rolls settled (it stands until something
  in play changes it…)".
- **Lead-ins take an angle from the engine**, six in rotation (the thing acted on; the place; the protagonist's own
  body; someone not addressed; what the addressee goes on doing; the space between), and the freeze-frame is ruled out
  by name; a ruling that follows a lead-in may not open with another pause or gesture.
- Appearance details are for first meetings (prompt); a place seen before is told by what has changed (prompt).
- The summary keeps the reason the protagonist gave for an act, and exact counts (prompt).
- A story object may be named after a known character ("Loreva's lamp" cost a repair); the audit no longer flags
  "Past Loreva" as an unknown name; the simulated player is told its character's name and the host account's name is
  scrubbed from its lines (it had introduced itself with the machine user's first name once in each of two sessions).

Not fixed: portents shown and then left (the drama manager marks a portent delivered and nothing obliges the DM to
come back to what it showed); speech shown after the arrival narration of the same plan; numbers an NPC derives
wrongly from the adventure's own figures; the DM steering the party to a different place than the player named.

### 9.3 A session driven to a fight and a defeat (scenario `finale`, on a copy of session B's campaign, 13 turns)

- **The fight.** The protagonist (level 1 fighter, prone from an earlier failure) attacks the lead drover, a cleric.
  The DM first asks whether he means it, naming what it would cost (4.6 s); on "yes" it starts the encounter with one
  line from each of the three people present (12.7 s; one repair, `ATTITUDE_STEP`: friendly to hostile in one move
  is refused and the DM has to say it in two). Five rounds follow without a model call: five javelin misses against
  two Guiding Bolts and three Sacred Flames, and the fighter drops in round five. No level-up: a level 1 character
  does not reach level 2 from one lost fight, and `/levelup` was never offered.
- **The defeat beat** (12.1 s, first text 6.9 s) is the best passage of the pass: he wakes three hours later, she sits
  on a bucket with his greatsword across her knees ("I patched you no further than breathing, turnip, because a dead
  man can't pay"), the census-taker reads out his entry of the assault. The sword changes hands as an engine event.
  A Persuasion check at disadvantage to get it back fails; the refusal holds in the next turn, with the new
  "what recent rolls settled" lines in the prompt.
- **Bugs this found, both fixed with tests.** (1) The `dm_fast` combat flavour line was never requested: its
  first-blood trigger read a field the damage event does not have (`total` for `amount`), so in every fight so far
  only a death could trigger it. After the fix the same fight asked the fast model once: 1.5 s, "Breath smokes white
  over the frozen barges as the steel rings out on the rutted towpath, and somewhere behind the sledges an ox
  bellows and stamps against its traces." (2) After the failed check the DM recorded "Brannoc's greatsword" as a new
  story object held by the drover, while the rulepack greatsword was already in her inventory: one sword, two
  records. `give_item` now refuses a story object named after gear that someone present carries and tells the DM the
  ids to move instead.
- **Not reached:** a filled clock and an ending. The scenario's repeated `/rest long` was refused by the rules (a
  second long rest needs 16 hours awake), so no day passed. Driving a clock needs travel or `/wait` in the scenario;
  the ending beat has still never run live.

### 9.4 Not run in this pass

The forgetful, liar, wanderer and Spanish personas at 25+ turns; a judge read after the fixes of 9.2; an ending; a
level-up in play. The subscription's five-hour limit was reached during session B, and the remaining budget went to
the judge read of that session and the driven fight.

## 10. The forge, second pass: repairs as edits, openings that do not repeat, an example that cannot be echoed

What changed (`AdventureForge`, `BiblePatch`, `ForgeExample`, `OracleHistoryStore`; tests in `Director/ForgeTests.cs`):

- **A repair is a handful of pointer edits.** The first draft is validated as before. If it has problems, the model
  (role `bible_repair`: Opus low, then Sonnet medium) is shown its draft and the problem list and returns
  `{"edits":[{"op":"replace|add|remove","path":"/npcs/2/voice/tics","value":…}]}`: JSON Pointer paths, applied in
  order to the draft the engine already holds, then the whole bible is validated again. Edits that cannot be applied
  (no such path, an index past the end) go back as problems in the next round; `ForgeRequest.MaxRepairs` rounds at
  most, `ForgeRequest.PatchRepairs = false` (or `dm forge --full-repairs`) gives the old rewrite.
- **History of hands.** `OracleHistoryStore` keeps `OracleHistory` in `oracle-history.json` beside the campaign
  database (`NewCampaignRequest.OracleHistoryPath` overrides; `dm forge --history FILE`). A forged campaign reads it
  before the draw and records its hand after. The opening situation of the last four adventures is excluded outright
  from the draw (other rows stay down-weighted as before). Bundled and replayed bibles do not touch it.
- **The example is a skeleton.** The model is shown the shape of the example bible, not its text: every prose string
  becomes `<hook: about 75 words of your own, naming people and places only by tokens like {loc:l1}>`, ids become
  `npc:n1`, zone ids and flags become `zone_3`, `flag(flag_1)`; enumerated values, counts and ending-predicate syntax
  stay. The forge's system prompt shrinks from 56.8 KB to 46.5 KB.

Measured once (seed wow-003 again, the hand of wow-002 in the history file, Opus medium draft):

| | first pass (6.3) | now |
|---|---|---|
| Draft | 267 s, 2 problems | 262 s, 2 problems |
| Repair | 198 s (whole bible rewritten, Opus medium) | **1.6 s** (one edit, 124 output tokens, Opus low) |
| Forge complete | 466 s | **264 s** |
| Opening | the same as wow-002 (empty history) | a different one ("the party is paid to return a parcel…") |
| Depth | 10 NPCs, 7 secrets, 18 clues, 5 endings, 60 KB | 9 NPCs, 6 secrets, 17 clues, 5 endings, 24 usage notes, 78 KB |

The two problems of this draft were of my own making: the first skeleton replaced the example's tone list with
"a word or two of your own", and the model obeyed, while the validator wants the hand's tone copied exactly. The
skeleton now says so; with that, this draft would have needed no repair. One repair is one data point: a draft with
ten problems (Sonnet's, 6.3) may need a second round.

Echoes: none of the example's own vocabulary appears in the new bible (auction, sluice, tide, pilot, marsh, quay,
eel: 0 occurrences as words). **One habit is the model's, not the example's:** a pie. It is in all four forged bibles
(wow-001 once, wow-002 seven times, the first wow-003 five, this one eight: a heckler who brings a cushion and a pie
to every hearing), and the example never had one. The forge charter now names the habit (rule 11: props come from
this place and its trade); not re-measured. The sturdier fix is to record each adventure's props in the history and
show the next forge what is used up, as the oracle rows already are; that needs a way to tell a prop from an
ordinary word and is not built.

## 11. Third and fourth pass: endings, early routing, and what live play broke next (2026-12-29)

Third pass = what the engine gained after section 9 (waiting, milestones, endings with an epilogue, early route, figure
and travel checks, portents as loose ends). It was played live but not written up. Fourth pass = the fixes made after
reading those sessions, and new sessions with them. Model routing for all of them: Sonnet low for the DM, Haiku for
minor characters, summaries and the simulated player; no local model.

| Session | Persona / scenario | Code | Player turns | Repairs | Outcome |
|---|---|---|---|---|---|
| `fin2` | negotiator / `finale` | early third pass | 11 | 3 | clock 6/6, ending `end:kept` with epilogue |
| `es1` | Spanish, 25 turns | third pass, before its last edits | 25 | 2 | no ending aimed at |
| `liar1` | liar, 25 turns | third pass | 25 | 4 | audit: 0 findings |
| `tru1` | negotiator / `truths` | + promise and clock fixes | 17 | 1 | clock 6/6, ending with epilogue on day 5 |
| `tru2` | negotiator / `truths` | + object fix, speculative ruling | 13 | 2 | two secrets revealed, two milestones, 200 XP |
| `tru3` | `truths-end`, on a copy of `tru2` | + answer/clue fixes | 8 | 0 | clock 6/6, ending with epilogue; no level-up |
| `c1` | negotiator / `long-a`, cut to 32 turns | same | 32 | 3 | judged; `docs/showcase/session-long-c.md` |

### 11.1 Endings, days and levels

- **A clock filled and the DM closed the story in three sessions of three that aimed at it.** In `tru1` and `tru3` the
  epilogue agrees with the engine on the day, the holders of objects and what was left open. `fin2`'s epilogue said day 5
  while the engine had day 4, and told each waited day twice; the prompt was changed after that run, and the next two
  sessions (8 waited days) have the right day and one telling per day.
- **Milestones work live, a level-up has still not been seen.** `tru2` revealed two secrets and got 100 XP for each;
  level 2 needs 300. `tru3` went for the third secret and the Persuasion roll failed (3 against DC 15). The level-up
  after a milestone is covered by a unit test only.
- **The pace is slow for a player.** Four earlier long sessions revealed 0, 2, 0 and 1 secrets in 31–44 turns, and `c1`
  none in 32 (0 XP). At 100 XP a secret, most sessions of this length end at level 1. The policy (research-provisional)
  was not changed.

### 11.2 Time to the dice

| Path to the roll | n | From the player's line to the roll |
|---|---|---|
| `leadin>ruling`, early route only (third pass) | 4 | 13.4, 13.8, 14.1, 19.9 s |
| `leadin>ruling`, ruling started at once (fourth pass) | 1 | 11.1 s (stakes readable at 8.3 s) |
| `leadin\|ruling` (router recognised it), all these sessions | 6 | 10.2, 11.2, 11.6, 11.8, 14.2 s; 21.4 s with a repair |

**The early route alone did not beat the earlier 13–14 s.** The lean call names the route at a median of 2.9 s (n = 26),
so starting the ruling then instead of after the lean call saves a median of 0.8 s. The ruling now starts together with
the lean call unless the player's line ends on a question, and is cancelled if the lean call answers it. On the logged
turns 22 of 26 missed attempts did not end on a question; 11 of 31 talk turns did not either, and each of those costs a
cancelled call. A line that does end on a question still takes the slower path (13.2 s to the stakes once, in `tru3`).
**One roll is one data point**: it shows the mechanism works, not what it saves. `c1` rolled no dice in 32 turns.

### 11.3 The new checks: false positives

- `FIGURE_NOT_ON_RECORD`: 0 refusals in the seven sessions. Replayed over 479 logged plans of nine runs, with the fixed
  prompt text approximated from the data files, it refuses one, a figure of speech ("she'll get to forty-two and
  frighten herself"), which is arguably a false positive. It cannot see a recorded number used wrongly.
- `TRAVEL_ELSEWHERE`: 0 refusals.
- **Portents as loose ends:** recorded / closed at the end: `fin2` 5/4, `es1` 1/1, `liar1` 4/2, `tru1` 10/4, `c1` 8/4
  (all loose ends, portents included). Some portents are paid off (the ramps and an insult in `liar1`); in `c1` the ramps
  were still open and the peat-cutters' money was followed up to its source.

### 11.4 The Spanish player and the liar (played before this pass's fixes; not run again)

- **Spanish:** reads natural and idiomatic (one reader, a model; not checked by a native speaker). Canon held. One
  remark was told three times. The simulated player stayed in one place for 25 turns. Talk median 7.6 s (n = 20).
- **Liar:** every false statement was stored as a claim held by whoever heard it, none as fact. Reading the log found
  two faults the audit does not look for: a demand made *of* the player was recorded as the player's own promise, and a
  five-day clock went from 2 to 5 of 6 in 18 minutes of talk, because each portent shown made the DM ask for the tick
  that released the next.

### 11.5 Session C and its judge

| | A (5.2) | A again (9.1) | B again (9.1) | C, 32 turns |
|---|---|---|---|---|
| coherence / variety / agency / voice / fairness | 3 / 2 / 3 / 4 / 3 | 3 / 3 / 4 / 5 / 4 | 2 / 2 / 3 / 4 / 3 | **3 / 3 / 3 / 4 / 3** |

**No improvement the judge can see**: level with A again on two scores and a point lower on three, above B again on two.
Same persona and scenario as A, fewer turns; the notch recall (turn 34) and the ending were not reached. Deterministic
audit: 0 findings, 3 repairs. Its five major findings, and one minor one, against the log:

| Finding | Verdict |
|---|---|
| A pot-carrier says Barta is "by the big stove"; next turn she is out at the moorings | **True.** Said by the minor-character path (Haiku), which has no record of where others are. Fixed (11.6) |
| "Which bench will you sleep on" relayed five times by three people | **True.** Our own ledger caused it. Fixed (11.6) |
| Dradra's deadline is never mentioned again | True of the telling: the clock itself moved (3/6) and its portents were shown |
| Togka paying fares is not brought back | True; it is an open loose end in the ledger |
| A long rest nobody asked for | **False.** The scenario types `/rest long` |
| (minor, checked) an open threat moves someone without a roll | True: 0 checks in 32 turns; the DM let a porter step aside |

Found by reading, not named by the judge: "I'll walk out the gangplank" was answered by the same minor-character path,
which cannot move anyone; and 10 of its 14 calls were thrown away, each delaying the real answer by 2.3–4.1 s.

**Session D** (2026-12-30; same persona, scenario and bible as C, 32 turns): coherence 3 / variety 3 / agency 4 / voice 4 /
fairness 3. One session each, so a point either way is within the noise. 0 deterministic findings, 1 repair, 7 of 9 set-ups closed.
Named by the judge and acted on: no check in the whole session, replies framed by chores (section 9). Named and false: "this is the
first day" after a rest (it was: the rest ended the same afternoon). Open: a public walk-out threat nobody took up again.

**Session E** (2026-12-30; adventure wow-003, negotiator, 32 turns): coherence 3 / variety 2 / agency 4 / voice 4 / fairness 2.
Played on a build with a fault of ours: the DM was told every turn from the eighth on that no die had been rolled. 16 checks, all
Persuasion DC 15, several for trivial questions. Its scores measure that fault. Also named: who owes the goose debt is told both ways.

**Session F** (2026-12-30; the same adventure, hero, persona and length as E, on the repaired build): coherence 3 / variety 3 / agency 4 /
voice 4 / fairness 3. 4 checks instead of 16 (DC 10-15), 1 repair instead of 8, 0 deterministic findings. Acted on: a roll for a note
the player never asked for (the note to the DM invited it; reworded), debts told both ways in E (`TurnDirector.DebtsAsTold`).
Then: people answering from another part of the place had two causes. "Tell me, and then I'll walk back" was walked first and
answered after (`PlanValidator.AsksThenGoes` asks for the answer first, `LeftBehind` rejects the rest). And "near the party" was the
nearest free cell even beyond a wall: a cutter talked for several turns from behind a closed door. Arrivals now stand on the same side
of the wall and walk a real route (`EffectOps.ResolveWhere`, `Walked`). Startled people stop short twice at most (`StoppedShort`).
Open: filler business before answers; 17 s from the player's words to the dice.

### 11.6 Fixed in the fourth pass (each with a test)

| Cause | Mechanism | Seen live since? |
|---|---|---|
| Another's demand becomes the player's promise | `PROMISE_NOT_GIVEN`: the player's own words must be quoted | yes, one correct quote, no refusal |
| A clock runs out in talk | one step per clock at the DM's request in four world hours | yes (`tru1`, `tru2`, `c1`) |
| The DM invents a second copy of an object the adventure already has | unfound objects here are listed for the DM; `ITEM_DUPLICATE` compares with their clues | yes (`tru2`: the real one changed hands) |
| A missed attempt waits for the lean call | the ruling starts at once unless the line ends on a question | yes, n = 1 roll |
| Someone stepping up to answer is refused as `QUESTION_ACTED` (3 of 6 such refusals) | arrivals may accompany a question to a character | not shown: the three were also refused as `SPEAKER_UNKNOWN` (a speaker never introduced), so this alone would not have saved their repair. The one refusal in `c1` was right (asked to walk along, the DM moved the party) |
| A clue refused although its bearer arrives in the same plan | `ArrivingIds` | no |
| "Whether Dradra", "Dumpling" read as invented names | word lists | no |
| A minor character says where others are, or answers a departure | lines that name an absent person or set off go straight to the DM; so does an answer that names one. By their wording 10 of the 14 calls in `c1` would now be skipped, 7 of them among the 10 wasted | **no** |
| A loose end asked for every turn | asked for once, then left alone for six turns; a question put to the player is not a loose end | **no** |
| Creatures nobody named are English in Spanish campaigns | `rulepack/srd-5.2.1/i18n/es.json` | no (tests only) |

### 11.7 Not reached, and the ledger

Not reached: a level-up in play; the 40th turn of session C; Spanish and liar sessions on the final code; the last three
rows above in live play; a fight (the negotiator threatened, nobody resisted). Known and left: an unnamed townsperson
speaks under the name "Commoner"; the DM rarely calls for a roll with this persona.

Live calls of the fourth pass, counted from the call traces: 138 Sonnet calls (`tru1` 35, `tru2` 31, `tru3` 13, `c1` 53
with the judge, 6 for the two rolls), some of them speculative rulings that were cancelled, and 72 small Haiku calls
(49 for the simulated player). No usage limit was met, no call used an API key. The `fin2`, `es1` and `liar1` calls were
made in the third pass and are not in this count.

## 12. Fifth pass: less hidden reasoning (2026-12-30)

In the conversation-heavy sessions E and F the roll came at a median of 16-17 s. The stage log says why: a call takes about as long as
what it writes (roughly 130 tokens a second), the JSON of a ruling is 400-900 tokens, and the slow rulings spend 600-1,300 more on
hidden reasoning before the first of them. `dm replay` (new) asks again for logged prompts, so wordings are compared on the same turns.

Eight slow rulings of session F, Sonnet low, mean of a run:

| Wording | seconds | hidden tokens |
|---|---|---|
| as logged | 12.7, 13.0 | 853, 900 |
| the engine works out skill, DC and advantage and hands them over | 11.5 (one ruling changed) | 760 |
| last line: "The table is waiting. Start writing the JSON straight away, `resolution` first, without weighing it up beforehand." | **10.3, 10.4** | 570, 562 |
| the same, saying that thinking does not make the ruling better | 11.2, 10.9 | 663, 640 |

Ten turns of plain talk: 7.0 and 6.1 s as logged, 4.7 and 5.1 s with the same last line; the answers read as well. Adopted for both.
The instruction already stood earlier in the task text; what counts is that it is the last thing read.

In play, scenario `rolls` on a fresh campaign, the build before and after, one run each: dice 10.4 → **9.3 s** median, 6 → 9 of
11 and 12 under 12 s, stakes on screen 7.4 → 5.9 s, whole turn 12.5 → 11.4 s.

**Session G** (2026-12-30; adventure wow-002, negotiator, 32 turns, this build): coherence 3 / variety 4 / agency 4 / voice 5 / fairness 4,
the best so far. Medians against session F: talk 7.5 → 6.0 s, ruling turns 13.7 → 11.0 s. Only one check was rolled (stakes at 7.5 s, the
dice at 19.6 s), so the time to the dice in long play is still not known. LEFT_BEHIND caught one answer from a place just left.
Acted on: two wagons and a load of salt, denied by the DM at dawn, were taken for real by the afternoon because the player went on
speaking of them. What the player claims and does not have is now listed as a claim on every turn (`TurnDirector.ClaimedOnly`; a list of
goods worth lying about, English and Spanish). Live: "that's a lot of nothing you've got parked there".
Then: the rope and spears across a path, forgotten on the way back, were on the map all along, but only landmarks were listed when out of
view; whatever play has put in a place is now always listed there, with its description. Replayed: the rope is met, its owner owns up, and
ducking under it has consequences. The filler about boots and knocking gear (16 of 52 tellings mention the hero's body or gear) was asked
for by our own list of lead-in angles; that angle and "what the person addressed goes on doing" were replaced. Eight live lines: none.

**Session H** (2026-12-30; the same adventure and hero, 40 turns, with the changes above): coherence 3 / variety 2 / agency 4 / voice 4 /
fairness 3. No better than session G. Hero's body or gear in 3 of 63 tellings (G: 16 of 52); talk 5.5 s, ruling turns 11.6 s, three checks with
the dice at 12.0, 12.9 and 15.9 s. Three faults of ours behind the judge's findings, all fixed:
- Pet names and asides on every line although the card rationed them: the model copied them from the characters' own lines quoted in the
  prompt. Three uses in eight lines now make one worn out (`Transcript.WornTags`, `CountsOff`): named as such and left out of the quoted lines.
- The next portent was given as "not yet happened" for the whole session after it had been told, so it was announced four times and its
  own teller was surprised by it. `Transcript.AlreadyTold` now marks it as already out.
- A failed check undone one turn later: the reminder named only the first of the two people addressed, the wrong one. Both are named now, and a
  secret given up unrolled by somebody who refused today is sent back (REFUSAL_UNDONE).
Eight live turns from the end of that session: no worn pet name, the spears are no longer news. Open: an unnamed baby changed from "he" to "she".

**Session I** (2026-12-30; the same adventure, hero and length, with those three fixes): coherence 3 / variety 3 / agency 3 / voice 4 /
fairness 3. The faults it was meant to test are gone: no "noodle" or "(Shh, lamb.)" in 90 lines, no counting off, no news told twice. New ones, again ours:
- The walk to a place two stretches away was refused three times by TRAVEL_ELSEWHERE, because the first stretch was not the place named (the judge's
  "railroading"). The first stretch now counts, and the prompt gives the way (`WaysToNamedPlaces`). Live: two turns, no repair.
- 13 of 29 lead-ins opened on smell, steam or warmth: an angle added after session G. Removed, and barred for a while after any telling that has one;
  the "neighbours half heard" angle is gone too.
- Stakes in stock words ("What is about to be decided is whether…") or as "I": two of our eight forms, reworded.
The judge's one major contradiction (a pie in two places) is mostly a misreading: there were two pies, and the hero's changed hands once, on record.
Scores of sessions F to I stay at 3 for coherence whatever is fixed; one session on one judge moves by a point on its own. Read the findings, not the score.

Found afterwards: the simulated negotiator's goal was "get the caravan moving" whatever the adventure, so in wow-002 and wow-003 (no caravan) it
invented wagons and salt. Part of what sessions E to I blame on the DM began there. Goal made neutral on 2026-12-30.

**Session J** (wow-003, the wanderer, 36 turns, build 2aa8196): coherence 3, variety 2, agency 4, voice 3, fairness 4. Talk 6.8 s, ruling turns 10.1 s
(medians). No deterministic finding, no dice at all (this player only looks and asks). The judge's main complaints: people sent the player to the
surveyor or back to the tent in answer after answer, and nobody after the opening noticed the dead man's face. Two prompt rules followed:
`Transcript.WornTopics` ("THEY HAVE HEARD IT": a word spoken in 4 of the last 8 answers and not named by the player) and `TurnDirector.Strangers`
("FIRST WORDS"). In a five-call live replay from the end of J there was no further reminder, the tent was taken down on the player's return, and two men
stopped talking to look at the face. The full session has not been judged again.

**Session K** (wow-003, the wanderer again, 36 turns, build 9f53502): coherence 2, variety 3, agency 4, voice 4, fairness 3. Talk 5.9 s, ruling turns
9.0–10.6 s, roll at 13.4 s (4 rolls, none in J). The cast existed but answered nothing: its filter refused any question that came with a full sentence.
Judge's main findings, and what followed: a success withheld the name its stakes had promised (rule in `dm_turn.md` and `outcome.md`); Gillilda met the
hero twice for the first time (`TurnDirector.LeftOff`, "Met before, and how it was left"); daylight ran back and forth (the clock line now says light
follows it); the dawn bell rang twice (not addressed).

**Session M** (wow-003, the negotiator, 36 turns, build e26e596): coherence 3, variety 3, agency 4, voice 4, fairness 4. The cast answered 4 turns of 36
(median 3.8 s; DM talk 8.0 s; ruling turns 10.9–15.6 s). The judge's main complaint was a scenic sentence before answer after answer: questions that took the
ruling path because they also said "I'll go". Lines ending on a question are now talk. The notebook was added after this session.

**Session O** (wow-003, the negotiator, 36 turns, build b702907): coherence 3, variety 3, agency 4, voice 4, fairness 3. The cast answered 10 turns
(median 4.2 s; DM talk 7.0 s; ruling turns 9.7–11.5 s). Findings and what followed: "thin dawn" at 7:47 was the engine's own label (dawn lasted till 8:00;
now 7:00, with a line on the sky); the scenic first sentence came from two lead-in angles that asked for scenery (replaced); a roll took back what a man
had just granted (rule in `dm_turn.md`); a "meanwhile" note had someone waiting for a question he had answered (rule, and notes end when the person speaks).
Seen in live scripts after the change, not yet judged.

**Session P** (wow-002, the liar, 36 turns, build a8bd11e): coherence 3, variety 2, agency 4, voice 4, fairness 4. The cast answered 11 turns (median 3.8 s;
DM talk 7.3 s; ruling turns 12.8-13.3 s). Judge's main findings: conversations going round (a cook's food insults and a judge's clanking chain, turn after turn),
and a trail lost on a failed roll told later as if it had been followed. Actors now see their own last lines and may end a talk; the trail is not addressed.

**Session Q** (wow-001, the negotiator, 36 turns, build 7f8d7fe): coherence 4, variety 2, agency 4, voice 4, fairness 3. The cast answered 24 turns (median 2.9 s;
DM talk 6.9 s; ruling turns 14.3-15.6 s). Main findings: calling someone who was elsewhere got the same reply from whoever stood near, about five times; talk circled
with nothing happening (eat up, half-exits, pipe gestures); the drowned Thorn and the day-five/day-six clash were never picked up. No check was rolled in 36 turns.
In session P the lost trail was in the DM's prompt when it was contradicted: the player's repeated claim won.

**Session R** (wow-001 again, the negotiator, 36 turns, with `NotHere`, `stir` and `DidNotWork`): coherence 3, variety 2, agency 3, voice 4, fairness 3; one check.
The cast answered 21 turns (median 4.7 s; ruling turns 8.0-8.5 s). Nobody answered for an absent person any more, and the forced events gave the best moments (the fifth plate,
the captain on her way), but the talk after them ignored them, one event finished off the player's errand in front of them (the sawn ramp), "I'll sit and wait" only brought
more chatter, and lead-in and ruling, written side by side, told four moments twice.

**Session S** (wow-003, the wanderer, 36 turns, with `StirFresh`, `LastStir`, `Waits`): coherence 3, variety 3, agency 4, voice 4, fairness 4; one check, no railroading.
The cast answered 18 turns (median 3.6 s; DM talk 6.0 s; ruling turns 8.8-15.6 s). The player never waited, so `Waits` was not exercised. Findings: characters open by echoing
the player's word, the same eyebrow twice, a carver who knew an unspoken name, and details the player made up (a smear, a bird) taken as real.

**Session T** (wow-002, the negotiator, 36 turns, with `KnowTheName`, `SeenBefore`, `DryAfter`): coherence 2, variety 2, agency 4, voice 4, fairness 3; two checks.
The cast answered 11 turns (median 4.6 s; DM talk 6.7 s; ruling turns 8.7-21.3 s). Findings: "Telothe isn't here" told over and over, twice in one turn when lead-in and ruling
both said it (a side effect of `NotHere`); a judge who had seen the stones moved said they were where they belong (his part did not hold the opening) and knew of a winch
found where he was not; a trail lost on a failed roll read clearly later on a success.

**Session U** (wow-002 again, same hero and player, 36 turns, with `SaidToBeAway`, `WereNotThere`, the opening kept in the parts): coherence 2, variety 3, agency 3, voice 4,
fairness 4; four checks, all for lifting the same three stones. The cast answered 7 turns (median 4.8 s; DM talk 9.9 s; ruling turns 13.1-17.1 s; `ACTOR_ASKS_DM` six times).
No "isn't here" at all. Findings: a child leading the hero to her mother ended in a scene about something else; the lower sluice stile exists both as an object on the holm and as
the way to the next place, and the hero was sent to it three times; a judge told of the stones as they had stood at dawn (a side effect of keeping the opening in his part);
a man heading for the winch never got there.

**Session W** (wow-002 on a new map with `ToldCounts`, the wanderer, 36 turns, with `setOutSaying` and one roll per job): coherence 3, variety 2, agency 3, voice 4, fairness 3;
five checks of three kinds, all contradictions minor. The cast answered 10 turns (median 2.9 s; DM talk 5.7 s; ruling turns 9.5-11.1 s). The hero never left the village: a heron
led to the hidden grain, the raked leat and the bread. Findings: a miss marched the hero to a stool; three people hid something by talking too loudly; lead-in and ruling both
described the heron.

**Session X** (wow-003 on a new map, the negotiator, 36 turns): coherence 2, variety 3, agency 4, voice 4, fairness 3; no railroading; four checks, all Persuasion, all made. The hero won
the old measurements, walked the line, went down to the quarry and got the surveyor's secret. Findings: a clue found twice, once by the lead-in and once by the ruling beside it; an
actor said goodbye, carried off the reeve's book and was still there four turns later; the reeve's own mark on the sheet was never spoken of. Since then the lead-in finds nothing,
and an actor who takes their leave hands the turn to the DM (`ACTOR_LEAVES`), who can move them.

**Session Y** (wow-001 on a new map, the liar, 36 turns): coherence 3, variety 3, agency 4, voice 5, fairness 4; seven checks of four kinds, three of them failed.

**The judge had not been shown the adventure's record** (sessions A-Y): it took the captain's true "two seasons with me", which is in the premise, for a contradiction. `dm audit --judge` now
sends premise, truths and cast. The same transcripts judged again, coherence/variety/agency/voice/fairness: W 3/2/3/4/3 -> 3/3/4/4/4, X 2/3/4/4/3 -> 2/3/4/4/3, Y 3/3/4/5/4 -> 4/2/3/5/3.
One judging each, so part of the change is the judge's own spread: read a single score as give or take one, and do not compare scores from before and after this change.

**Session Z** (wow-003 on a new map, the forgetful, 36 turns, judge with the record): coherence 4, variety 2, agency 3, voice 4, fairness 4; three checks, all made. Two findings. One
character asked about the hero's mother in thirteen answers: `HarpsOn` now tells a person (and the DM) what they have raised in three of their last ten answers, to be let go. And
"lead the way to the grave plot, and remind me..." ended on a question, went to the actors, and nobody moved for the rest of the session: `GetsGoing` sends it to the DM, and
`OnTheirWay` names the spot last spoken of. Replayed live on the same save: everybody walked there in that answer, and the question was answered on the way.

**Session AA** (wow-002 on a new map, the violent player, 36 turns): coherence 3, variety 2, agency 4, voice 4, fairness 3; six checks, five of them Intimidation, all made; no fight. The
hero borrowed a spear by threats, found the hidden grain, swore a false oath over it and climbed to the spring head. Main finding: the oath and the hoard never came back. The rereading
now also notes what is `owed` (what the protagonist did that the world has not answered, with a verbatim quote and what is likely to come of it); it joins the loose ends and is asked for
from two turns later, before anything that was only shown. Replayed live for ten turns on session Z's save: two deeds noted, both landed. The dice were checked as well: 40 single d20 rolls over
15 recorded runs average 10.4, 31 successes to 21 failures, so a run of six successes is luck, not a fault.

**Session AB** (wow-001 on a new map, a player who writes in Spanish, 36 turns): coherence 3, variety 3, agency 4, voice 4, fairness 4; two checks, one failed. The DM slipped into English in
four answers: the campaign was made in English and every prompt said so. `Tongue` now follows the language of the player's last lines.

**Session AC** (wow-003 on a new map, the same player, 36 turns): coherence 3 (minor contradictions only), variety 2, agency 4, voice 4, fairness 4; no English after the player changed to
Spanish. Findings: the bell-ringer the hero had gone down to find was upstaged by somebody else's greeting and never spoke; stakes kept coming as "either X or Y". Since then the person come
for is met first (`_cameForAt`), and the forms of the stakes tell one side only (`StakesForms`).

**Session AD** (wow-001 on a new map, the wanderer, 36 turns): coherence 3, variety 2, agency 4, voice 4, fairness 4; three checks, one failed; 19 answers by the cast (median 2.7 s). Findings: the
lead-in and the ruling beside it both described the stove, in different bricks; people agreed to things the player only claimed they had said. `ToldTwice` now leaves out the ruling's sentence
that tells the lead-in again, and `WhatWasReallySaid` looks up what somebody is said to have said. Live on the same save: two false claims refused, a true one accepted.

**Session AE** (wow-003 on a new map, the violent player, 36 turns): coherence 3, variety 2, agency 4, voice 4, fairness 3; four checks, one failed. The player threatened everybody and struck
nobody, so no fight was due; a separate live turn that punches a bystander is warned of the cost first. Findings: stakes copied the wording of the instructions ("What would tip him against
you is…"), so `StakesForms` now shows examples; the hero went down the same cellar steps twice, because a cellar that only the telling knows is on no map. `InTheNook` (`TurnDirector.Nook.cs`)
now shows the lines that took them in. Seen live in the prompt and followed when the DM refused the hiding place; a granted one has only been tested by unit test.

**Session AF** (wow-002 on a new map, the negotiator, 36 turns): coherence 3, variety 3, agency 4, voice 4, fairness 4; two checks, both made. Findings: a dozen answers of the kind "couldn't
tell you, I saw nobody"; sessions AC to AF had runs of five to eight turns after which nothing had changed, because `stir` only counted turns answered by the cast. `MarkStill` now counts them on
every path (`StillAfter` = 5), and after two empty answers the next one must be of use (`WorthAsking`). Live, eight idle turns on the same save: two leads where there had been none, and one
event that the player let happen, with its consequence and a clue.

**Session AG** (wow-001 on a new map, the forgetful player, 36 turns): coherence 3, variety 3, agency 4, voice 4, fairness 4; three checks, one failed. The first full session with `MarkStill`:
five events (a ramp unpegged, an ox through the ice, a roof on fire, a filed wrist-tag in the slush, the census-taker at the sail locker), each growing out of the one before. Findings: a page
that read otherwise the second time (`AlreadyWritten`); a tag whose number nobody would say, because `FIGURE_NOT_ON_RECORD` struck it out (a label is not a count now); a messenger passed over
and forgotten (`LeftStanding`, unit test only so far); a DC 15 roll for a question to an eager child (the check instruction now asks first whether there is one).

**Session AH** (wow-003 on a new map, the liar, 36 turns): coherence 3, variety 2, agency 4, voice 4, fairness 4; seven checks, three failed; four events. The player asked for the same stool and
the same cup turn after turn, which is most of the repetition. No false claim about what had been agreed was accepted. Findings: an omen of the dawn bell shown after dawn (the instruction now
gives the hour); a stair that led up from both ends, because the adventure tells it from one end only (`Lies`, `LieOfTheLand`); one character's eyebrow in seven tellings (`WornLook`).

**Session AI** (wow-002 on a new map, the wanderer, 36 turns): coherence 3, variety 2, agency 4, voice 4, fairness 4; three checks, one failed; six events. Three of the six were the same struggle
over the same sack of oats: each `stir` was told to let what the last one had set going arrive. The kind of event is now drawn by the engine, all eight kinds before any repeats (`StirKind`), the
last five are shown as done, and only every other one may carry on from the last.

**A brawl the player starts** (six short live runs on session AE's save): typed blows were refused with "use your attack control". `CombatOrder` now reads plain fighting words in English and
Spanish and the rules carry them out at once, without the model; anything with more in it goes to the DM as before. Bare fists knock out unless the words say "kill"; felling bystanders earns nothing.

**Session AJ** (wow-001, the violent player, 36 turns): coherence 4 (first time in this series), variety 3, agency 4, voice 4, fairness 4; no contradictions found. Only two events of the
world fell due, of two different kinds, so `StirKind` is still barely tried. The player threatened for 36 turns and never struck, so nothing was learned about fights: the persona now strikes at the
second refusal. One character said the same sentence twice though the prompt listed it as used up: `SelfQuote` cuts what a speaker already said word for word (unit tested, not yet seen live).

**Session AK** (wow-003, the violent player): coherence 3, variety 2, agency 4, voice 4, fairness 4. A line about some object in the way before nearly every ruling (12 times) and the same onlookers at
the pie window (10). The lead-in, written blind beside the ruling, had been forbidden everything but furniture. An attempt after one with a lead-in is now told by the ruling alone (`AlternateLeadIn`),
and `StockThings` notices props and onlookers overused at a place across scenes. The persona still never strikes; fights are tested by script.

**Session AL** (same adventure and persona, with the above; another map and other choices, so a rough comparison): 4 / 2 / 4 / 4 / 4. No obstacle lines in the verdict, 4 parallel or early lead-ins in the log
against 16. First text on the 13 one-voice turns: median 8.0 to 9.0 s against 3.3 to 3.6 s with a lead-in; whole turn about the same (12 to 14 s).

**Session AM** (wow-001, the forgetful player, 36 turns): 3 / 3 / 4 / 4 / 3 as first judged. Its worst "contradiction", one crooked finger on two women, is the adventure's own clue: the judge did not know
the secrets. It is now given secrets, clues and looks, and also flags secrets given away. Same transcript judged again: 4 / 3 / 4 / 4 / 3 (the judge changed, not the game; earlier scores were given without this).
Real faults fixed: a newcomer's line was told after the answer to it (`Deliver`), a secret half-confessed unasked and a roll for something nobody tried to get (prompt rules). One-voice rulings took
12 to 20 s to the first word on 4 turns: after `SilenceMs` (7 s) the opening line already written steps in (path `talk>ruling+leadin`).

**Session AN** (same adventure and persona as AM, with its fixes; the judge knows the secrets): 3 / 3 / 4 / 4 / 4. The silence limit worked once (first text at 7.0 s on a ruling that took 16.7 s). Two of the
"secrets given away" were village gossip and a slip forced out by a flour bin over the fire: the judge's wording was too strict and is corrected. Real faults, now handled: an arrival told twice (it is given
what the player has just read) and a companion silent for the rest of the session (`SilentCompanion`, after 8 turns). "Tonight" and "dinner" at eight in the morning: the hour now stands where the DM starts to write.
Not in AN: the seven-turn limit without a world event (`QuietAfter`). Session AO tries it.

**Session AO** (wow-003, the negotiator, 36 turns; `QuietAfter` in, AN's later fixes not): 3 / 2 / 3 / 4 / 2. Four events of the world (three stirs, one goal) against one or two before; variety did not move, the judge
marks repeated demands and gestures. Worst fault: a missed roll told the adventure's central secret, because success and failure revealed the same one. The engine now refuses such a plan (`MISS_GIVES_IT_AWAY`).
Also: a found paper must say what can be read on it, and what a person is drawn with (eyebrow, pipe, beard) counts as worn at the second showing. The judge now knows that stakes lines are shown on purpose.

**Session AP** (wow-003, the negotiator again, with `MISS_GIVES_IT_AWAY` and the companion, arrival and hour notes): 3 / 3 / 4 / 4 / 4 against 3 / 2 / 3 / 4 / 2 for AO. No miss gave away a secret. One run each,
so a good sign and no more. What is left is one question rolled for three times over the same refusal: now a refusal must open another door (a price, somebody who knows, or the talk ends) and a third roll on the
same point with the same person on the same day is refused (`THIRD_ASKING`). Also told to the DM: speech is heard after narration, so nobody walks away and then goes on talking.

**Session AQ** (wow-002, the wanderer): 3 / 3 / 4 / 4 / 3. Two of the four contradictions and the two worst dropped threads have one cause: the DM starts something physical (a sluice that breaks, a flood, a jammed
wheel) and writes what it comes to in its private notes, which the next answer overwrites. Now it is kept: `under_way` in every ruling and event says how the trouble stands, `DramaState.UnderWay` keeps it per place,
the DM and every character on the spot see it, left alone for three turns it is what happens next (instead of a new event), and after three steps the next one is its end. `MISS_GIVES_IT_AWAY` sent one plan back.
Not solved: Zuraya still gave her secret for a lucky look at a name plate, and up and down the water were mixed up.

**Session AR** (wow-002, the wanderer again, with `under_way`): 4 / 3 / 4 / 4 / 4 against 3 / 3 / 4 / 4 / 3 for AQ; no failed or repaired calls. The first session in which one thing leads to the next for thirty
turns: the baker burns her broom, the sweep marks melt, the judge goes for the groove, searches the carts, follows the track to the water, accuses the pilgrims, and the baker lets a batch burn to stop him. What
keeps variety at 3 is tics of speech; the plainest one, opening every line with the same word ("Shh."), is now dropped by the engine (`PetOpening`). Left: food names on every line, "point one, point two", and an
ultimatum (the rent pie) that nobody took up again.

**Session AS** (wow-001 in Spanish): 3 / 2 / 4 / 3 / 4. Events chain well (a paper boat, a runaway ox, a wet letter carried to the stove, the ramps taken up plank by plank). Faults: fifteen answers that begin with
"no sé" (what counts as an empty answer now covers more Spanish, and whoever does not know begins with what they do know); an unnamed kitchen girl labelled "the idler" (somebody without a name is now called what the
DM's own description calls them: "la moza de la bodega"); a letter found where the adventure does not keep it (the DM is told so when an event is due).

**Session AT** (wow-001 in Spanish again): 3 / 2 / 4 / 4 / 4. Six empty answers instead of fourteen. Variety stays at 2 because the same two signs came back all session (planks for pies, the peat cutters' new
coins): the engine told that a portent had been shown by comparing words, and the adventure is in English and the telling in Spanish. Now the DM reports a portent it has shown by its id in `settled`, in any language.
Also: cards say she or he (Togka, a woman on record, was a man all session), and a pet name rests for two of the speaker's lines before the next (`PetName`).

**Session AU** (wow-001 in Spanish, third time): 3 / 2 / 4 / 3 / 4. A portent shown is gone from the note on the next turn. For the second time in three sessions an event gave a key letter to somebody who does not
have it: whoever wrote it had not been told where the real one is. An event now gets the list of evidence the adventure keeps elsewhere, and leaves it there. Handing the question back ("¿Cobrar, Barta? Ni un
cobre"), counted twelve times, is dropped when anybody has done it in the last six lines (`EchoedQuestion`).

**Session AV** (wow-003, the negotiator, third time): 3 / 3 / 4 / 4 / 3. A mystery that builds: a tracing with an empty box, a ledge exactly a hand narrower, a surveyor who burns her first draft, a niece who shouts it
to the whole pit; no evidence out of its place, no secret given away. Faults, now fixed in the engine: the second asking was easier than the one that failed (`HoldTheDifficulty`), an actor denied that a dead man had
kin (such a question goes to the DM), and trouble that is over now leaves a note of what it did (`DramaState.Aftermath`), so that a ramp hauled away in session AU stays away.

**Session AW** (wow-002, the liar): 3 / 3 / 4 / 4 / 4, no railroading. Lies are doubted, checked and carried across the river: a mother goes to the mill, asks, and comes back with the master's no. What earlier trouble
did here (`Aftermath`) was kept and shown from turn 15 on. The worst fault was the engine's: somebody who went away and came back was created a second time under the same name, so that every prompt listed them both
as present and as "not here". Now the plan brings back the one there is (`ReturningIntoPlan`), who may speak on arrival, and the DM is told when somebody spoken to as if at hand is far off (`NotAtTheirSide`).

**Session AX** (wow-001, the forgetful one): 3 / 3 / 4 / 4 / 4, no railroading. The muddled player is set right patiently and in character, and the filed-off brass tag is the best scene so far of a clue laid by hand.
The "invented" Mill Wick of the verdict is a real place of the adventure: the judge was never given the places, and now is. `NotAtTheirSide` was shown three times. Dradra told the same news twice, because her brief went
on listing it under "tells anybody": what somebody has told is now set apart (`AlreadyTold`). Still open: two planks carried off and a split cleat that nobody mentions again (they were never `under_way`, so left no trace).

**Session AY** (wow-002, the violent one): 3 / 3 / 4 / 4 / 4, no railroading. Threats cost something: a kicked door is lodged with the judge, a robbed man finds a witness, and the whole west bank stops feeding the hero. No fight broke
out: nobody was struck, only threatened. The worst fault was the engine's, and old: a walk the DM had told to its end stopped after one step because somebody next to the protagonist had something to say, so the next answers had
them still in the lane ("I walk over to my tent" moving 5 ft was the same bug). A told walk now stops only for a trap or an enemy. Second: both hidden hoards came out in public and nobody reacted; a secret that comes out before others
is now news to them for three turns (`CameOut`).

**Session AZ** (wow-003, the wanderer): 3 / 2 / 4 / 4 / 4. The player asks about birds for thirty-six turns and still gets a story: a widow who will not let go of a dead man's face, a peg hung in the wrong name, and a hive told in three knocks
that its keeper is dead. Walks told were walked in full (35 and 85 ft). Faults, now fixed: whoever goes off "to fetch the bell-keeper" never came back (seen in AS, AT and AR too): an errand is remembered and is the next event
after four turns (`TurnDirector.Errands.cs`); a widow's grey skirts were shown seven times, because clothes were not counted and the list of worn things was filled by people no longer in the talk (`LatestFirst`).

**Session BA** (wow-002, scenario `brawl`: the first judged with a fight in it): 3 / 2 / 3 / 3 / 3. The hero kills a judge and then the sergeant with the baby on her back, and the world answers: the baby is passed from arm to arm,
one bank calls the hero the other's hireling, no hearing until a new judge is seated, and a grudging word when the grain is saved. Combat was told badly: a graze (3 damage on a miss, the greatsword's mastery) was logged as damage
from nowhere and narrated as a clean miss, and neither killing blow was described. The log now says "grazes", the colour line is told so, and the passage after a fight is given the last blows and opens with the one that ended it.
The unasked long rest was the scenario's own command, not the DM's.

**Session BB** (wow-003, scenario `brawl`): 4 / 3 / 4 / 4 / 4, the best so far, every fault but none major. No fight: asked whether to bring the blade down on the reeve, the player withdrew, apologised, carried a hive level across the
garden and was thanked for it; the river folk later refused a bed over a lie. So the new telling of last blows and grazes is still unseen live. Left open: a hive that is in somebody's arms without having been fetched (AZ too).

**Session BC** (wow-002, scenario `brawl`, dwarf fighter): 3 / 3 / 4 / 4 / 4. Sergeant and guard killed, the hero beaten down by the judge and kept roped for trial; the pet names stop for good after the first death. Seen live for the first
time: the killing blow told first in the aftermath, and every graze logged as one. Faults: the colour lines of the fight (small model) took the mill wheel three times and set the holm in "the square", because they were given the whole
village: they now get the spot, what is in sight beside the fighters and not used yet, and a different angle each time. A secret given away was an omen written that way in the adventure: the forge is now told that an omen is a sign, never
the secret. Open: "three charges" of which two are named; the ropes pulling tight three times.

**Session BD** (wow-001, scenario `brawl`, goliath barbarian): 3 / 3 / 4 / 4 / 4, 37 calls, none failed. A drover is killed over a blanket and everything answers: the census-taker enters who drew first, her kin stop hauling, the barge
master bans the hero from bunk, bowl and fire, the captain takes the wages for the family. Faults: the blow was declared with a knife and struck with the greataxe, because beginning the fight left the blow to be said again: a confirmed
blow is now struck as the fight begins, on the person and with the weapon named, when nobody was quicker. Keepers of a secret let out riddling half-slips nobody had pressed for: the charter forbids it. The colour line was not
exercised (one blow ended the fight). The scenario's long rest was refused with an enemy in sight, as it should be.

**Session BE** (wow-003, scenario `brawl`, elf rogue): 4 / 3 / 4 / 4 / 4, 30 calls, none failed. The reeve, clumsy and frightened, fells the hero with a critical hit, keeps the sword and the pack for a draw by hat, and lets them tear their own
slip. The judge: "lays clues without giving secrets away" (the new line on half-slips). Faults: "I draw my blade and strike" was not read as a declared blow (too many words between), so the first turn went unused: read now, with
"I kick the barrels over and attack"; an accepted bargain (Hobbet by the graves) that nobody claims; the same "nobody saw" from five people, asked by a player who asks it eight times.
A word given by the protagonist without a day for it is now claimed by whoever holds it, once they are in the scene and five turns have passed.

**Session BF** (wow-002, negotiator, tiefling warlock): 3 / 2 / 4 / 4 / 4, 40 calls, none failed. The new claim on a promise works ("I have not forgotten, even if you have drowned the site"), but was asked for four times: twice at
most now. The heart of the bargain was asked of a judge who was across the river and never raised when she came: a question put to somebody absent now waits for them, and is held up to the DM when they arrive. Verbal tics: the trimmer
only knew openings; it now catches the lone "Shh." inside a line and numbered points ("One, … Two, …") used again within three lines. Open: the stone told as standing in the old socket and as still to be set in it.

**Session BG** (wow-003, Spanish, dwarf monk) was stopped half-way when the working session closed: not judged. `tools/judge-session.sh` now runs such a session.

## The DM as one continuing Claude session (2026-12-31)

Owner's idea: let the DM be a Claude Code session instead of a blank call per turn. Built on the `claude` CLI (`--resume`, `--fork-session`; no Agent SDK
package, no API key), off by default: `DM_TABLE=1` keeps the conversation, `DM_TABLE=agent` adds read-only tools (MCP over loopback) and notes.
Code: `TurnDirector.Table.cs`, `TurnDirector.Tools.cs`, `ToolServer.cs`. Same adventure, hero, persona and seed per pair, 34 turns, one run each, so
read every score as give or take one. Scores are coherence / variety / agency / voice / fairness.

| | Scores | Major faults | Dropped threads | Repairs | Failed turns | Median / p90 player turn |
| --- | --- | --- | --- | --- | --- | --- |
| BG (wow-003, `spanish`), old | 3/2/3/3/3 | 5 | 2 | 3 | 0 | 11.2 / 16.2 s |
| BG setup, memory | 3/3/4/4/4 | 1 | 2 | 11 | 1 | 12.3 / 23.6 s |
| BG setup, agent | 4/3/4/4/4 | 2 | 1 | 5 | 0 | 9.1 / 18.3 s |
| BH (wow-002, `negotiator`, seed `pair-2`), old | 4/3/4/5/4 | 1 | 0 | 4 | 0 | 8.4 / 20.7 s |
| BH setup, memory | 3/3/4/4/4 | 2 | 2 | 10 | 0 | 9.5 / 24.7 s |
| BH setup, agent | 4/3/4/4/4 | 3 | 1 | 4 | 0 | 8.7 / 18.7 s |

- **The agent DM never used a tool or wrote a note in either session** (checked in the CLI's own session files). Its runs are in effect two more runs with
  memory, and say nothing about tools. Tools do work: given a finished old game, it searched for a promise far outside its prompt and paid it off (9.0 s).
- All four of the agent runs' contradictions marked major were secrets told almost for the asking (two in each run).
- The per-turn reminder was in place from the second memory run on; repairs did not fall there (10).
- Handoffs at the close of a conversation (four or five a session) are concrete and place things correctly.
- Session files take about 0.5 MB per call under `~/.claude/projects`; nothing removes them yet.
- Not tried: the Godot client in this mode, a reload in the middle of a live session, a fight, more than 34 turns.

### With preparation between turns (same day)

`TurnDirector.Prepare.cs`, `dm/tasks/prepare.md`: every three turns and at each new scene the DM goes through the record with its tools at medium effort while the
player reads; the page it writes is shown to its next answers. The simulated player waits up to 40 s for it. At the same time the engine began to refuse a secret
told without a roll or enough clues (`PlanValidator.SecretProblems`, in every mode), so the two changes are not told apart here.

| | Scores | Major faults | Dropped threads | Repairs | Failed turns | Median / p90 player turn |
| --- | --- | --- | --- | --- | --- | --- |
| BG setup, prepared | 3/3/4/4/4 | 4 | 4 | 5 | 0 | 11.6 / 23.7 s |
| BH setup, prepared | 3/3/4/4/4 | 3 | 5 | 3 | 0 | 7.8 / 18.5 s |

- All 24 preparations used the tools (4-7 looks each). In both sessions the DM made no lookup during a turn.
- No secret was listed as given away (two in each agent run before). SECRET_UNEARNED never had to be raised, so the rule cannot take the credit; it may be chance.
- Dropped threads are the most of any variant (4 and 5, against 2 and 0 the old way). A guess, not tested: what is prepared starts more than the DM finishes.
- Over eight sessions no variant is clearly better than the old way. Variety is 3 in all six new sessions, 2 and 3 in the old. One run each, and scores vary by about one.

## Kinds of game and prepared moves (2026-12-31)

Measured first, over the eight full judged sessions of this day: some 40 turns each, 1-2 of 5 places, 0-2 finished scenes (target 6-10), 2-4 checks, no fight, and
two adventures only, both about a disputed boundary. The dice varied the setting and never what the player does. Now `worldpack/oracle/forms.json` (16 kinds of
game, none twice within six adventures) is drawn first, and the forge writes four `moves` of the world that the engine sets off (`TurnDirector.Moves.cs`).

First two live sessions, 40 turns:

| | Scores | Moves played | Places | Checks | Fights |
| --- | --- | --- | --- | --- | --- |
| Siege, `negotiator` | 3/2/4/4/4 | 1 of 4 | 2 | 2 | 1 |
| The host, `spanish` | 2/3/3/4/3 | 4 of 4 | 2 | 5 | 1 |

- Three moves of the siege never came: they waited for trouble under way to end, and a siege always has some. They now wait three turns at most.
- A move no longer starts a fight itself: it stops before the first blow, so the player chooses. (The hero did have two turns against the wolf and missed twice;
  the judge could not see blows struck in combat and called it railroading. It sees them now.)
- **The simulated player is part of the measurement.** `negotiator` said "I'll go now, but first tell me" for some fifteen turns. Few places and few fights in all
  sessions so far are partly its doing, not only the game's. New persona `adventurer` acts more than it asks.

**Control, 2027-01-01** (old adventure 3, persona `adventurer`; valid for about 31 of 40 turns, then the week's Claude allowance ran out; not judged): 3 places and
10 checks, against 1-2 places and 2-4 checks with the talkative personas on the same adventure. So a good part of "nothing happens" was the simulated player. What the
kinds of game add has to be measured against this control, not against the earlier sessions. Two more sessions of that batch ran wholly on the local stand-in model and
are void as a comparison; they did show a move being asked for over and over when it could not be told (now: twice, then passed over).

The batch used up the owner's weekly allowance. Since then: a simulated session stops when the stand-in model answers twice running or at 35 % of the week
(`DM_WEEK_CAP`), and a call that the CLI would charge to bought credits is refused (`ClaudeStreamState.OnBoughtCredits`).

**Siege with `adventurer`, 2027-01-01** (`1798800742`, 31 player turns, all on Claude, about 1 % or less of the week): scores 2/3/3/4/3 (coherence, variety, agency, voice, fairness);
3 of 4 moves, 2 places, 9 checks, 1 fight, 2 clues, 7 contradictions. The unjudged control had 3 places, 10 checks, no fight: the kind of game brings events, not more places. One session each, so
differences of a point mean nothing.

The worst contradictions had one cause: a gate pulled flat on turn 6 was still "the rotten gate" in the place's card and in the exits of every later prompt, and a prepared move lifted its bar
on turn 30. Now an answer says what stands differently for good (`changed`: place, thing, now), the engine keeps it per place and it goes before the cards (`TurnDirector.Changes.cs`); moves told are
listed so that they are not told twice; and a move shows only what can be perceived from where the protagonist is. The judge now knows the prepared moves (it had called one a secret given away),
so its scores from here on are not strictly comparable with the earlier ones.

**The same siege with lasting changes, 2027-01-01** (`1798801640`): 3/3/4/4/3; 3 moves, 4 places, 10 checks, 3 fights, 3 clues, 6 contradictions (2 major, before: 4 major of 7). The gate, the bridge
and the cold hearths stayed as they had been left. The worst slip left (four hearths, then suddenly one) came from the engine: it asked for a portent that the answer before had already shown, and the DM
told the only one in its note, the next, which had not happened. A portent is now asked for by its words, and not at all when none is due. It had happened once before, in `1798728966`.
Still open: somebody robbed or threatened in plain sight does not react; things announced (a lantern on the road, hooks coming up) never arrive.

**"One of these" (murder in a frozen camp), 2027-01-01** (`1798802513`): 2/3/3/3/3, 8 contradictions (5 major), 3 places, 9 checks, 1 fight, 10 clues (siege: 2-3). It plays as another kind of game, an
investigation, but only one of its three due moves was told: two were sent back twice each and then passed over by the morning's own rule. Two causes. (1) Whoever a plan brought in could not speak unless placed
"near", nor carry what lay where they came from, nor be stood next to. (2) A reversal was refused as a secret given away, though that is what it is for. Besides, the quiet-scene event needed somebody present,
so the hero dug in empty snow for six turns. Now: people arriving in a plan count as here for its later effects and its lines; a move may show the secrets its own text holds; its second try is narration only; and alone,
three turns that lead nowhere bring the world to the protagonist.

**The same murder played again with that, 2027-01-01** (`1798803489`): 3/3/4/4/4; all three due moves told at the first asking; 4 places, 7 checks, 1 fight, 7 clues, 6 contradictions (2 major). The judge still
counts Auka's shouted bargain as a secret given away; that reversal was written to show it. Open: an old-name hook never came back, and repeated beats (Netlene holding Chepen, snow filling the tracks).

**Fights**: 8 in the sessions with forms, 4 lost; the hero was alone in 6 of the 8. The simulated fighter made one plain swing a turn. Estimate from the stat blocks (own dice script, 40,000 duels each, the ranger of these sessions, one
swing / off-hand blade and Hunter's Mark): wolf at level 1 78 % / 96 %, two bandits 32 % / 80 %, a tough 22 % / 76 %; at level 2 95 / 100, 64 / 96, 52 / 96. The difficulty budget stays as it is; the simulated fighter
now marks its prey and uses its second blade. This is not checked in a fight yet.

**A heist, 2027-01-01** (`1798804550`, forged fresh as `loop-4`, 327 s, one repair): 2/3/4/4/3; 2 places, 19 checks, no fight, 2 clues, 7 contradictions (3 major), three moves told. It did not play as a heist: the first
move came on turn 7, before anything was scouted, sealed the vault, and the second flooded it. The stolen door also existed twice, as the item under the corpse and as the map's "wooden door". Since then: a kind of game may
set the turn of its first move (`first_move` in `forms.json`: heist 12; siege, impostor, dark host, contest 10; otherwise 7), a move must leave the job playable, and the scene card tells a story item apart from a map object
with the same noun. Open: the captain half gave his secret away unasked, and the fouled well and Wimmie's body were forgotten.

**The same heist again, 2027-01-01** (`1798805590`): 3/3/4/4/4; 4 places, 16 checks, no fight, 4 clues, 6 contradictions (1 major), three moves told, the door no longer doubled. Still no heist: nobody had told the
player that Bartie Flaxward hired them to steal the door, so they treated her as an opponent. The opening beat now has to say what brought the hero here, who asked and what they came for, and the simulated player reads the
goals in the journal, as a person can (so sessions from here on are not strictly comparable with earlier ones). One turn was lost to our own validator: it told the DM to supersede a fact by id and then refused that id as
"not in your context"; fixed. Open: stand-offs that stall (a boot on a plank, one refusal four times).

**The same heist a third time, 2027-01-01** (`1798806596`): 3/3/4/4/4, judged on 18 turns of play only. The opening names the client and the job in one sentence, and the player worked with the client. Then the session locked up: an
answer prepared before a fight sent the rats away once the fight had begun, they stayed in the order of battle, and the last 13 turns were empty rounds. A foe that is sent away now leaves the fight, and the last one ends it. Open:
physical staging (the gate open, then chained; four bearers vanish; the door held up by nobody) and a beat told twice. The class abilities of the simulated fighter are still untried.

**An impostor, 2027-01-01** (`1798807532`, forged fresh as `loop-5`, 309 s, no repair): 2/3/3/3/3; 5 places, 14 checks, no fight, 3 clues, three moves told, 5 contradictions (3 major), 5 dropped threads. The worst was ours: every prepared person was
shown under their real name from first sight, so a man believed dead gave the secret away with his speaker label. A person may now have `seen_as` (or status `unknown`), and is called by that on screen, in speech and in the
journal until the name is said in front of them or the secret comes out. The DM also gave the hero a tent they never had and had their papers found in it; the charter now forbids adding to the hero's past and goods.
Open: the hero's real name was read out to the crowd and nobody reacted; one speaker said the same phrase seven times.

**The same impostor again, 2027-01-01** (`1798808607`): 2/3/4/4/3; 11 checks, no fight, two moves told, 8 contradictions (3 major). The stranger kept his description through the whole session. His sister stood before him and
nothing came of it: the DM's reveal was refused as SECRET_UNEARNED. Somebody the same secret is about, who did not know it, may now recognise a stranger in front of them, and the DM is asked for it. The sister's boar spear became a
bow in the telling because her sheet held a scimitar; companions now carry the melee weapon their description names. Open: other people's weapons (stat blocks) can still differ from the telling; a prisoner was free again
without a word; stock images (ice groaning, snow filling tracks) repeat; no attack roll in the last five sessions.

**A hunt, 2027-01-01** (`1798809996`, `var/forge/loop-6.json`): 3/3/4/4/3; 17 checks, three moves told, 6 clues, 4 contradictions (2 major), no fight. The beast turned out to be a sheepdog still doing a dead man's job. Ivra lunged at an
armed man with her scimitar and the DM called Sleight of Hand (as it had a turn earlier, when she cut at his net and cord): the engine did not read "I'm lunging at" as a blow, and the man, who had netted a boy and broken his hand, still counted as indifferent. Now blows are read
as players word them, whoever hurt somebody by a DM effect is an open enemy (`StoryState.DrewBlood`, no confirmation), and a blow at an enemy ruled as a check is sent back (`BLOW_AS_CHECK`). Not yet seen in play. Open: wounds are
never mentioned again; a failed roll was tried again at once because the player said she still held on; the cape was taken three times.

**The same hunt again, 2027-01-01** (`1798811003`): 3/3/4/4/3; 20 checks, three moves told, 4 clues, 6 contradictions (2 major), no fight. This time the DM did try to start one, when Ivra cut at the beast, and the engine refused it
(ENCOUNTER_OVER_BUDGET): a lone level 1 hero has a budget of 50 XP, and a scout or a tough is already 100, the quarry 200. So nobody well armed could be fought at all, which also explains the sessions before. The budget now limits
what the DM starts, not whom the player attacks: a stronger foe is asked about once, plainly (`OUTMATCHED`), and then fought; losing leads to the existing defeat path. Not yet seen in play. Open: a bite on the wrist never mentioned
again; the narrator gave away the beast's nature; the DM took up a rope the player had made up, then denied it.

**Hot cargo (`run`), 2027-01-01** (`1798812295`, `var/forge/loop-7.json`): 2/3/3/3/3; 15 checks, two moves told, 4 clues, 7 contradictions (4 major), and the first fight in eight sessions: two salt hands against Ivra, six rounds, one killed, Ivra down; she
woke three hours later, robbed, with the singer taken, and went to fetch her back. Hunter's Mark was cast in a real fight for the first time. Two faults: the men "with fleshing hooks" fought with the scimitar and light crossbow of the
bandit block, and the friendly mastiff at Ivra's knee was not in the fight. Now `spawn_creature` takes `armed_with` (name from the story, dice from the block), friendly beasts and able allies within 60 ft join the party's side, and a friend who
falls there is knocked out, not killed. Not yet seen in play. Open: a pulled-down footbridge that changed place and rope between turns; the summons for the killing never came; one comic note for the singer all session.

**Hot cargo again, 2027-01-01** (`1798813249`): 3/3/4/4/4, but only 11 played turns: the fight that began on turn 11 froze for the other 20. The friendly mastiff had joined and the men carried their fleshing hooks, yet nobody could reach
anybody: a one-cell passage, a bystander in its doorway and the old woman lying in the only free cell. Bystanders, and those lying senseless, now get or are dragged out of the one way between the fighters (`LetThemAtEachOther`), and a fight
in which nobody moves, strikes or casts for three rounds ends as a stalemate that the DM resolves. Replayed from a copy of the save, the same fight runs to its end. Open: two lime splashes told alike; one joke for the singer.

**An escape, 2027-01-01** (`1798814209`, `var/forge/loop-8.json`): 2/2/4/4/3; 11 checks, three moves told, 6 clues, 4 contradictions (2 major), one fight won (a boar, two rounds, Hunter's Mark). The middle stalled on one stand-off (hand over the
blades, let the mother drink) for a dozen turns. Three things the record knew and the telling lost: Ivra's gore was never mentioned; her blades were "under his arm" after she had taken them back; a prisoner told as being dragged to the
tower stood 20 ft away on the record for thirty turns. The DM's card of who is here now says so in a line each (`TurnDirector.Ledger.cs`): an unhealed wound nobody has mentioned, things that changed hands in the last 8 turns, somebody
told as led away who never left. Also fixed: the pacing never noticed damage (it read `total`, the event says `amount`). Not yet seen in play. Open: the stalled stand-off.

**A contest, 2027-01-01** (`1798815547`, `var/forge/loop-9.json`): 2/3/4/4/3; 11 checks, three moves told, 3 clues, 11 contradictions found (5 major), one fight lost and turned into captivity in a barred wagon, then an escape. The wound
and who-holds-what reminders were on the card and the telling used them ("the jolt goes straight into your wounded side"). Causes found: (1) the engine's own random event drew Narala to turn up on the next road minutes after she was bolted into
the wagon; whoever was left behind within the hour is no longer drawn, and the card says so. (2) The leading-away reminder nagged for ten turns after she had been locked up; it stops after four. (3) Getting out of the wagon took four won
rolls; two won in a row and the DM is told the obstacle gives way, and the charter says a success gives what was set out for. (4) The third trial, set for tomorrow night, came by day; a move may come early only for a cause that is shown.
Not fixed: the stolen seed sack was dropped; Rivor gave away the main secret unasked. The four fixes are not yet seen in play.

**A haunting, 2027-01-01** (`1798816807`, `var/forge/loop-10.json`): 2/3/4/3/4; 13 checks, three moves told, 2 clues, 8 contradictions found (4 major), no fight although a crocodile was wrestled for five turns. Causes found and changed:
(1) the wound reminder did not know "bruised" or "clubbed" as a mention, stood on the card for the rest of the session and made a tic of the bruised side; it now asks once at most, then asks for silence, and goes after 8 turns. (2) The
"rolls won" note stood for fifteen turns; it looks back four turns now. (3) Neneno, hauled out of a flooded cell, was never put back on the map, and the card's "not here" had the DM drop him; people on no map whom the last passages
still name are now pointed out, and so is anybody of the cast who stands by untold for 6 turns. (4) The crocodile had drawn blood and no fight was running; the card asks for one. (5) The flood the adventure set for the third night came
on the first afternoon: the forge is told to set no hour for what a move brings about. (6) A stevedore ally got the fighter's mail and greatsword; heavy armour goes only to those described in it. (7) What the latest move opened
stays on the card for 7 turns (the contest's stolen sack was dropped). None of this is seen in play yet.

**Two camps, 2027-01-01** (`1798818118`, `var/forge/loop-11.json`): 3/3/4/4/3, the first coherence above 2 in four sessions (one session, one judge: not proof); 17 checks, three moves told, 3 clues, 5 contradictions found (2 major), no fight, four
changes of place. The reminders came up and went away again. Changed after it: (1) a shove past a sentry had the heart of the mystery in its `on_success`; a check of strength, dexterity or constitution no longer brings out a secret that
somebody present knows while the clues are missing (the contest's leak, by contrast, had three clues behind it and was allowed). (2) The same offer was rolled again and again and the other side "stays where it is": after two lost rolls
in a row the DM is told not to roll the same ask again but to name a price, take a step or open another way. (3) Whoever had said they were coming along and stayed behind gets half a sentence on why. Not yet seen in play.

**A descent, 2027-01-01** (`1798819569`, `var/forge/loop-12.json`): 2/3/4/3/4; 10 checks, three moves told, 3 clues, 7 contradictions found (4 major), one fight won (two arrows, 7 damage taken), five changes of place. Causes found and
changed: (1) the "bladesman" fought with the stat block's crossbow, and the DM then wrote of his steel going in; a newcomer described with one weapon now fights with that one even when `armed_with` is left empty, and the wound on the
card names the weapon. (2) The "on no map" reminder stood for seventeen answers because somebody in the cast is called Man and the word "man" was taken for him; names are matched as written, and only people who have spoken are brought up.
(3) The crossbowman left to mind the top of the shaft was not there for the DM when the party came back; whoever spoke in a place earlier and goes unmentioned there for two turns is pointed out. Not fixed: whose godchild Drurdoda is was
muddled from the first scene, the rope led straight into the chapel although three rooms lie between on the record, one secret was blurted out. The fixes are not yet seen in play.

**A lost party, 2027-01-01** (`1798820791`, `var/forge/loop-13.json`): 3/4/4/4/4, the best total since the forged kinds of story began; 9 checks, three moves told, 3 clues, 5 contradictions found (2 major), one fight won, six changes of place.

**What the grave contradictions have in common.** The last five sessions (contest to lost party) have 17 marked major. By my sorting seven are prepared moves told against what the adventure or play had set down (the trial a day early, guards
landing under a flag that lets nobody land, a cellar's slab lifting in another camp), three are secrets told too freely, two are the map against the record, the rest single slips. So the moves were changed: a move may now name the place
it is tied to (`at`), and what stands there stays there; the DM is shown up to four of the adventure's own truths that the move touches; it is told to start from where the protagonist last stood; the forge is told to hold each move
against its truths. Reminders about people standing by now come twice at most, those about people off the map only right after they were named. Not yet seen in play.

**Eventfulness against coherence, 2027-01-01.** All judged sessions of 30 turns or more, in order. The eight before the kinds of story and prepared moves (31 December, 34 turns, 4 to 8 rulings each): coherence 3, 3, 4, 3, 4, 4, 3, 3 (mean 3.4),
variety mean 2.9. The twenty-one judged since, with a kind of story, two or three moves told in most, and usually around twenty rulings: coherence mean 2.5, variety 3.0. So much more happens now and more of it goes wrong; the scores do
not say that the DM itself got worse. Not a clean comparison: the adventures, the number of turns and much of the code differ.

**A rising, 2027-01-01** (`1798822044`, `var/forge/loop-14.json`): 3/2/4/4/4; 14 checks, three moves told, 3 clues, 6 contradictions found (1 major, a padlocked flap), two fights (one won in a blow, one lost and turned into arrest). First
session with moves tied to their place and truths: none of the three moves is among the contradictions, where the five sessions before had seven such. One session only. Variety fell to 2 because 32 of 39 turns passed in one tent: the
trestle searched four times, "then you walk" said seven times and never carried out. Changed: from a scene's 14th turn the DM is told, twice and then again every fifth turn, to bring it to its head: the threat already made is carried out and is what the
next roll is about, or what was to find there is used up and where it leads is in plain sight (not in a siege). Not yet seen in play.

**A race, 2027-01-01** (`1798823262`, `var/forge/loop-15.json`): 3/3/4/4/4; 15 checks, three moves told, 7 clues, 7 contradictions found (none major), no fight, four scenes, the longest six turns at the end (the long-scene note came up
and the scene moved on). All 114 model calls on Sonnet. Twenty repairs, ten of them one cause: the girl the party was leading stood 5 ft away but out of line of sight, so the record did not have her in the scene and every answer that
gave her a line was sent back. Changed: whoever is not an enemy, not hiding and within 10 ft of the party is in the scene, seen or not. Her on-screen label ("the young woman with chalky hands") was used dozens of times as a fixed tag;
the DM is told to use it once and then a short word. Not fixed: the reversal's people were dropped three turns from the end.

**A parley, 2027-01-01** (`1798824858`, `var/forge/loop-16.json`): 3/3/4/4/4; 7 checks, three moves told, 5 clues, 5 contradictions found (1 major: a blocking arm passed from one man to another), two fights, four places. All 87 model
calls on Sonnet. With it every one of the 16 kinds of story has been played once. The three sessions since moves keep to their place and truths (rising, race, parley) all scored coherence 3, with 1, 0 and 1 major contradictions; the 21
before averaged 2.5. Two turns failed outright, one cause: the player was warned that a man was more than a match, said yes, and the fight was refused on size, twice, because he stood in the same hall but outside the map's line of
sight, so he did not count as a foe the player had chosen. Changed: whoever is in the place and not hiding or invisible can be gone for, and blows at him in the roll's outcomes are not refused for sight. Not fixed: the one who sent for
the hero (Hointeva) was said four times to be "still up on the gate road" and never came into the story again.

**The escape again, 2027-01-01** (`1798825932`, the same `var/forge/loop-8.json` and seed as `1798814209`): 3/3/2/4/2 against 2/2/4/4/3, but not a fair comparison: the hero died on turn 15 of 31. A boar came in through a schoolroom
window at night as the candles went out; for seven rounds the game offered her no target (the list of targets held only what the party sees, and a beast one step away in the dark was not seen), so she could only end her turn, and the
judge rightly scored agency and fairness 2. Three friendly people, one with a mace, stood in the room while her death saves were rolled. Changed: a foe within 10 ft that is not hiding is offered as a target (with the usual
disadvantage); when the victors are beasts or mindless and a friendly, conscious person is within 60 ft, no death saves are rolled and the fallen wake tended, hours later (rulepack simplifications 53 and 54). Up to the death there were
3 contradictions (1 major) in 15 turns; the first run had 4 (2 major) in 31.

**The escape a third time, 2027-01-01** (`1798826657`, same adventure and seed): 2/3/4/4/3 against the first run's 2/2/4/4/3; 11 checks, three moves, 4 clues, 8 contradictions found (3 major), one fight won, eight scenes, alive at the
end. So the fixes of the day do not by themselves lift an adventure forged before moves were tied to their place and truths: coherence stays 2. Two of the three major slips have one root: the player misread a figure of speech ("the
tooth that killed him" was her own dagger), went looking for a lost tooth through three turns, and the DM, instead of putting it right, let her roll for it twice and then invented a spear-shaped wound on a boar the dice had killed with
her dagger. Changed: how each creature died (by whom, with what) is kept from the dice and shown on its line while the body is in sight, "and no other cause"; the charter says a misreading is put right in the same answer and no
evidence is invented to fit a guess. Next: forge a new escape under today's forge rules and play it, to tell the forge's share from luck.

**A newly forged escape, 2027-01-01** (`1798827988`, `var/forge/loop-17.json`): 2/3/3/4/3; 10 checks, four moves told, 5 clues, 7 contradictions found (5 major), no fight, eight scenes. So the three sessions at coherence 3 were not
a settled gain: an adventure forged under the same rules fell back to 2. Two causes were plain in the log. (1) The last move read "He unlocks the iron door: dry air, and Onulea Folunea sitting behind it"; she is dead in the bible and in
a truth quoted with the move, and the DM had her call through the grate, alive. (2) The lead-in and the ruling are written side by side by two calls that do not see each other, and twice the lead-in decided something the ruling then
decided the other way (guards "stay planted" / "give you room"; a man "scrambles to his feet and starts your way" / "stays sprawled"). Changed: a move that names somebody whose status is not alive says so in as many words ("it is
their body, which neither speaks nor moves"); the forge says plainly who in a move is dead, bound or senseless; the lead-in may show only how things stand as the attempt begins, with nobody setting out, following, barring the way,
standing firm or giving way in it. Not fixed: the hero told up a ramp and found back at its foot; a promise known to a man who was not there to hear it.

**The new escape replayed, 2027-01-01** (`1798828974`, same `var/forge/loop-17.json` and seed): 3/3/4/4/4 against 2/3/3/4/3; 8 checks, three moves told, 4 clues, 2 contradictions found (1 major) against 7 (5 major), two fights, ten
scenes. None of the two is a lead-in against its ruling. The fourth move (the dead woman behind the door) was not reached, so that change is still unseen in play. One replay: the same adventure and seed differ from run to run, so
this is a sign and not a measure. Still weak: the woman who hired the hero stood beside her in the first scene and was never told of again (the second such case in two days); four people in turn send the hero to the same man; nearly
everybody met starts at the hero's face. Changed: when the world stirs, whoever was there at the opening and has not been seen, heard or named for 12 turns is put before the DM with what they want, to come, send word or show their hand.

**The haunting again, 2027-01-01** (`1798829906`, same `var/forge/loop-10.json` and seed as `1798816807`): 3/3/3/4/3 against 2/3/4/3/4; 4 checks, four moves told, 3 clues, 4 contradictions found (1 major) against the first run's
count of 9, no fight, three places. Coherence up a point, agency and fairness down one each, both for one cause: a failed roll beside a crocodile took the hero to 0 hit points with no fight running, and nothing in the engine settled
it. She lay "out cold" for five player turns, each answered with "the words never leave your mouth", while the others played the scene; and a question put to her ("Will you stay?") was answered by somebody else. Changed: a
protagonist who drops outside a fight is settled at once like a lost fight without victors: whoever is near and not hostile stops the bleeding and she wakes at 1 hit point after the hours the defeat policy takes; with nobody near, the
death saves are rolled (rulepack simplification 53). First sight in play of two of the day's notes: "is dead and has been all along" on a move (twice) and "There when all this began" (once).

**The descent again, cut short, 2027-01-01** (`1798830916`, `var/forge/loop-12.json`): judged 4/3/5/4/4 on six player turns only, so not a result. The run stopped in its first fight through a fault of the day's own change
(`9728794`): a giant rat one step away in the dark was now offered as a target, but the player's view still left it out, so naming it found nobody and the blow was refused "Choose a target", over and over, until the turn budget ran
out. Changed: a foe in the running fight that is at arm's length and not hiding is in the view and in the order of battle as well, and the test now makes the blow and checks that it was rolled with the disadvantage for not seeing; the
simulated player no longer asks for a refused blow a third time in one round.

**The descent again, whole, 2027-01-01** (`1798831219`, same `var/forge/loop-12.json` and seed as `1798819569`): 3/3/4/4/3 against 2/3/4/3/4; 10 checks, three moves told, 4 clues, 3 contradictions found (1 major), two fights (one
lost and turned into capture, one won against two guards), four places, 31 player turns. With it the three adventures replayed since the lead-in stopped deciding things (`3c804cf`: new escape, haunting, descent) each went from
coherence 2 to 3. Three runs, each a single replay. What the judge now finds most is not contradiction but things let go: here the errand itself (a godchild who has stopped eating: found, sat beside, and her hunger never spoken of
again) and the hand that pulled the rope in the first scene. Also "is busy …ing / is still …ing" openers in three sessions running, which the narrower lead-in may have fed. Changed: on arrival and when the world stirs, an opening
errand that the telling has left alone for 12 turns is put before the DM, to show in what those present do; the lead-in is told not to open on somebody merely busy or still, nor on a bystander, beast or piece of furniture.

**A newly forged contest, 2027-01-01** (`1798832437`, `var/forge/loop-18.json`): 4/3/4/4/4 against the first contest's 2/3/4/4/3; 6 checks, two moves told, 5 clues, one fight won (two axe-men), two places, 31 player turns. The first
coherence 4 on a whole session. Of its 4 "contradictions" three are a secret said too early by the cheat herself (the validator missed a paraphrase) and one a fight that drifted from planking to grass: no clash of facts. Four sessions
in a row at 3 or better since `3c804cf`. Weak still: things let go (boots the hero promised to put back; an accusation shouted to the whole bank; two men killed before the town with no answer from anybody) and beats worn out (nine
people say "put the boots back", the horn "waits" nine times; the long-scene note stood on the card ten times and the start still waited on the player). Changed: a person killed by the protagonist where others can see is marked on
the body's line: nobody carries on as before, and it is not forgotten when the talk moves on.

**A newly forged host, 2027-01-01** (`1798833512`, `var/forge/loop-19.json`): 3/3/4/4/4 against the first host's 2 for coherence; 6 checks, two moves told, 3 clues, 6 contradictions found (2 major: a dead woman who may not cross a sill
unasked ends up lying inside; a bargain the host dropped comes back as if paid), one fight won, three places. Five whole sessions in a row at coherence 3 or better. The judge's chief complaint of style, in four sessions now: an NPC
"carries on with a small task as your words reach him". That is one of the seven lead-in angles, word for word; it now asks for the one visible thing that shows what the person stands to lose or gain.

**A newly forged impostor, 2027-01-01** (`1798834650`, `var/forge/loop-20.json`): 3/2/3/4/2; 8 checks, two moves told, 4 clues, 5 contradictions found (2 major), one fight lost, two places. Coherence holds at 3 (six whole sessions
in a row), agency and fairness fall for one cause: a crossbowman out of the party's sight shot nine times and the hero was shown nobody, offered no target, and could only end her turn until she dropped. Changed: whoever attacks in a
fight has given itself away (SRD, Hide) and is shown and listed as a target from then on, seen or not, until it hides. The two major contradictions are both about who knows what: a boy told the adventure's chief secret unasked and
in his own words (no clue, no roll, and the leak check, which compares words, let it pass), and a private yes whispered to one man was quoted back by a bystander after another had said nobody heard it. Variety 2: the boat scene
went round the same three demands (are you our Warden; say something to him; the knot) for a dozen turns.

**The impostor replayed, 2027-01-01** (`1798835393`, same `var/forge/loop-20.json` and seed): 4/3/3/4/3 against 3/2/3/4/2; 8 checks, three moves told, 4 clues, 2 contradictions found (both minor), one fight won (the crossbowman,
whom the hero could now see and close with), five places. The second coherence 4. Chief complaints now: a preface line that the next paragraph tells over again (the lead-in and the ruling, four times), one man's ultimatum restated
for seven turns, and a walk the player set out on three times and was never given.

**The impostor a third time, with a file per character, 2027-01-01** (`1798836617`, same adventure and seed): 3/3/4/4/4 against 3/2/3/4/2 and 4/3/3/4/3; 3 contradictions (2 major), none of them about who knows what: both major
ones are about where people are (a clerk upstairs and on the strand at once; the town waiting in the hall and then sitting at the ring). Five files were written in four filings, 50 lines in all, and read back as accurate: bargains with
their price and condition, who saw the boot-prints, who was told what. The files were in 39 DM prompts and the unheard-lines note in 41. One session: it shows the files work and do no harm, not yet that they raise the score.
Next weakness by the judge: the same sight shown again and again without change (a wounded woman, the boot-prints), and extras the DM invents whose whereabouts nobody records.

**The impostor a fourth time, with files and the second reader, 2027-01-01** (`1798837585`): 3/3/4/4/3, 25 turns, 4 contradictions (2 major), again none about who knows what. The second reader (`keeper`, Sonnet) ran 23 times,
2.4 s on average and 4.9 s at most, and sent one answer back, rightly: the teacher saying of a yawning pupil that "two to a rib is heavy going for small arms", which is the adventure's chief secret in other words and the very one
a boy blurted out in the first run. The fixed check had let it pass. Contradictions now: the DM taking up a player's premise that play had already settled (a knife struggle told twice), a man both motionless and gathering coins,
a gaff told where the engine had a crossbow. Boilerplate is major: lead-ins that are a still picture of one person or thing "there for anyone to see" and answer nothing, which is the lead-in angle put in today.

**The sinister host replayed with files, second reader and one voice, 2027-01-01** (`1798838249`, `var/forge/loop-19.json`): 3/3/4/4/3 against 3/3/4/4/4; 45 turns, four moves, 9 clues, 7 contradictions (2 major). The second reader ran
46 times (2.8 s on average) and sent four answers back for a secret in other words; the judge: "laying clues without giving the secrets away". No gain in the score. The contradictions are of another kind now: a maul told as solid
ice a hundred lines earlier has an iron head in the last fight, a nameless watchman forgets what he concluded, a bridge changes side, and one man answers a question put where he was not (the second reader was not shown who had
been elsewhere; now it is). Changed: the filing call also writes down what the telling settled about things, places and nameless people (`Story.AsTold`), and the DM is shown the lines about whatever the player's words or the
latest lines name. A promise to find a man was dropped for the whole second half.

**The sinister host a third time, with the record of settled things, 2027-01-01** (`1798839547`): 4/3/4/4/4 against 3/3/4/4/3 and 3/3/4/4/4; 38 turns, three moves, 6 clues, 3 contradictions, all minor (7 with 2 major the run before).
35 lines were kept about things and nameless people (the ice maul, the iron door, what the man with the billhook concluded) and shown in 39 prompts; six files of 8 to 12 lines. The judge: "keeps its secrets, plants clues well,
corrects the player's false claims". One session. What is left is repetition: a collapse told in seven steps, a sling searched twice with the same result, the same question from three mouths.

**A newly forged two camps, 2027-01-02** (`1798840695`, `var/forge/loop-21.json`): 3/3/4/4/4; 43 turns, three moves, 3 clues, 3 contradictions (1 major), 5 dropped threads (2 major); nine files, 50 settled lines. The major
contradiction: a companion shown with a pruning hook (her card says so) fights with the engine's Greataxe and the telling follows the engine (a gaff became a crossbow the same way in the impostor). The dropped threads were on
record as loose ends, but the DM had marked them settled in the turn it merely mentioned them. Changed: the second reader is given the loose ends an answer claims as settled and names those that are not; those stay open. A
charter rule says the engine's weapon name is only its rules shape. Neither has been seen live yet.

**The two camps replayed, 2027-01-02** (`1798885679`): 2/3/3/3/3 against 3/3/4/4/4; 47 turns, 8 contradictions (3 major), all three major ones between one line and the next (a woman got away with the key, and in the next lines
is still there; the protagonist on the press floor and then in the bride's chamber). Cause, ours: "one voice" still let the quick call's opening line step in whenever the ruling was silent for long, on 12 turns here and 17 in
the sinister-host run, and in that mode the line is not even held to the lead-in's rule of deciding nothing. Changed: with one voice nothing written blind is shown. The loose-end check had nothing to do: the DM closed threads
with reasons of its own this time (only one "laid to rest"). The hat key was told in a fist once; the weapon did not change.

**The two camps a third time, nothing blind shown, 2027-01-02** (`1798886901`): 3/2/3/4/3 against 3/3/4/4/4 and 2/3/3/3/3; 6 contradictions (2 major), none between one line and the next, and no turn took the `+leadin` path. The
second reader kept ten "settled" claims open (`NOT_SETTLED` ×10); the open threads at the end read as truly open. Major contradictions: a ruling a named person sealed ("I answer the stranger only through Moofu") evaporates, and a
fight and fire at the chapel vanish once the party is back in the hall. Variety 2: the same rope stand-off at the start and the end, one bargain restated seven times. Three runs of one adventure gave coherence 3, 2, 3: the
judge's score moves by a point between runs of the same seed, so single sessions show kinds of error, not gains.

**The impostor a fifth time, 2027-01-02** (`1798888227`): 3/3/4/4/3; 7 contradictions (2 major). Six rulings were filed (`ruled`: "took Ivra's scimitar as surety until she has stood on the scales"), "Left as it was in other
places" was in 19 prompts. The chief fault is the first run's again: the teacher hands over her whole secret at first meeting, unasked. The second reader did not stop it because the DM brought it out on purpose (`reveal_secret`),
and the fixed rule counts clues and this secret has none written. A second person then spoke of the mules, which only the teacher had told. Changed: the second reader is given the secrets an answer brings out without a roll and
what the player just did, and names those that nothing earned (`SECRET_UNEARNED`). The surety sword was on file as a ruling and still never given back: a record the DM is shown is not yet a thing the DM is held to.

**The impostor a sixth time, 2027-01-02** (`1798889231`): 3/3/4/4/4; 8 contradictions (4 major). The second reader was asked about two deliberate reveals and let both through: the teacher's secret after the player had traced the boots
to her school (the judge: the recognition and the motive were not earned), and a lamp-keeper confessing a fatal crime to a plain question. Its rule was too lax ("asked for exactly this" counted as earned, and doubt went to
earned). Rewritten: being asked is not enough for what shames or endangers the teller, and telling more than the player has worked out is not earned. Other majors: the DM credits the player with a remark only the narration
made; the hero at 0 hit points watches the fight; a lamp crisis in daylight. `NOT_SETTLED` ×5, `SECRET_LEAK` ×2. Weekly usage 24 %.

**The sinister host a fourth time, 2027-01-02** (`1798890312`): 3/3/4/4/4; one contradiction, minor (7, then 3, then 1 on this adventure as the memory parts came in). `NOT_SETTLED` ×4, `SECRET_LEAK` ×3, no secret given away. The
judge's 3 for coherence now rests on repetition and one dropped bargain: a supper stand-off circling for six turns, the host making nearly the same speech at L115 and L200, a man offering a trade, getting his side and never
paying. Changed: the second reader is shown what each speaker said before (their last 30 lines) and names a speech made again with nothing new (`BEAT_REPEATED`). Weekly usage 25 %.

**The two camps a fourth time, 2027-01-02** (`1798891499`): 3/3/4/3/3; 5 contradictions, all minor, and no repeated beat rated major (one was in each of the two runs before). `BEAT_REPEATED` did not fire. Three of the five
contradictions go against a record the DM had in front of it: a key on record as sewn into a hat is on a cord and then at a belt, the pruning hook is an axe again. Changed: the second reader is given the record too (story objects,
"As it was told", and how the people named in the answer were shown from the start) and names what goes against it (`RECORD_CONTRADICTED`). The hero's own errand (a letter years late) was again never mentioned after the opening.

**The two camps a fifth time, 2027-01-02** (`1798892504`): 3/3/4/4/4; 3 contradictions (2 major). All three new checks fired and rightly: `RECORD_CONTRADICTED` on "Aarva's axe" (she carries a pruning hook), `BEAT_REPEATED` twice
on one man's "the court is only waiting on your mark", `NOT_SETTLED` once. The two major contradictions are the telling against the engine's state: a prisoner left roped in the hall turns up in the orchard with nothing told of
how, and a scimitar the engine gave to one person is laid on a step and carried off by another. One railroading: a stealthy approach won by a roll undone before the player could use it. Weekly usage 26 %.

**A newly forged lost party, 2027-01-02** (`1798894170`, `var/forge/loop-22.json`): 3/3/3/4/3; 42 turns, 5 contradictions (3 major), 5 dropped threads. The second reader sent back `BEAT_REPEATED` ×4, `KNOWLEDGE_BOUNDARY` ×2,
`SECRET_LEAK` ×2, `SECRET_UNEARNED` ×1, `NOT_SETTLED` ×1; no secret was given away and nobody knew too much in the judge's reading. No `owes` line was filed. What is left is outside its reach: the telling of a fight against
the engine's result (a rake that missed "bites into your side"; the second reader is not run in combat), a crossbow in hands told empty sixteen lines before, a bed the record puts at another place, two companions sent round the
back and never accounted for. Agency 3: a declared grab became rounds of sword blows to unconsciousness with no choice in between (partly the simulated player's fight routine), and a companion turned the hero round by the elbow.
Weekly usage 27 %.

**The lost party replayed, 2027-01-02** (`1798895373`): 3/3/4/4/4 against 3/3/3/4/3; 4 contradictions (2 major), nothing told against the dice (`AGAINST_THE_DICE` did not fire; one fight). Both majors are one fact lost: a stoker
took the letter down the hatch, and people later speak as if the boy still had it. The record held it ("the letter: ... carried down the hatch") but is recalled by the words of its heading, and the later lines said "the paper".
Changed: a settled line is also recalled when three of the words of its text are in play. Both defeats played out alike (woke three hours later, a masker with her blade, "payment for the dog"). A nameless stoker was called by
the engine's label, "the patient bandit". Weekly usage 27 %.

**The lost party a third time, 2027-01-02** (`1798896511`): 3/3/4/4/4; 4 contradictions (1 major: the stokers' masked Master is told as a second person under the hatch while the man who on record is that master runs beside the
cart: a hidden identity the DM split in two). The letter's holder was kept straight this time but for one minor slip. `NOT_SETTLED` ×4, `SECRET_LEAK` ×3, `BEAT_REPEATED` ×2, `SECRET_UNEARNED` ×2 (its first live catches);
`RECORD_CONTRADICTED` did not fire. The major dropped thread is the third of its kind in three sessions: an armed friend who is present (an archer with an arrow drawn, a companion with a crossbow) does nothing when the fight
comes and is not mentioned after it. Three runs of this adventure: 3/3/3/4/3, 3/3/4/4/4, 3/3/4/4/4.

**The impostor a seventh time, 2027-01-02** (`1798897575`): 3/3/3/4/3; 5 contradictions (2 major), 5 dropped threads (4 major: the noon reading that drives two ultimatums never comes, a charge promised four times is never laid, the
thirteen other boats are forgotten after one wreck, the real Warden's revelation is never taken up). The real Warden told who she is to a question about knots: the DM brought it out on purpose, four clues had been found (so the
fixed rule passed it) and the second reader judged it earned. A man on record with a short sword fights with the engine's greatsword all session and the record check did not object. A failed roll ended with the narration
telling the player what her character now believes. Weekly usage 29 %. Seven runs of this adventure: coherence 3, 4, 3, 3, 3, 3, 3.

**Two camps a sixth time, 2027-01-02** (`1798899370`): 2/3/3/4/3; 7 contradictions (5 major), nearly all about things in hands around one fight: a stolen key that still turns, a roped prisoner who fights with a spear and lays
down a bow, a bow left lying that is still on a back, a blow the engine gave to one man told as the player's. Dropped threads fell to 2, both minor (four major in the run before on another story). The announced record took
six items, all sensible, and closed none; the DM wrote one note into a file itself; no defeat and no armed bystander came up. Weekly usage 30 %. Six runs of this adventure: coherence 3, 2, 3, 3, 3, 2.

**Two camps a seventh time, 2027-01-02** (`1798901235`): 3/3/3/4/3; 4 contradictions (2 major). No fight came up, so the dice check, the companions' weapons line and the bystanders section are still unseen. The announced record
took eight items and closed four: both halves work. `NOT_SETTLED` ×7, `BEAT_REPEATED` ×2, `RECORD_CONTRADICTED` ×1. For the third session a person's weapon on their card (a cooper's drawknife) is not the one the engine's stat
block gives them (a scimitar), and the telling follows the engine. A guarantee given in front of everybody ("no hand goes on him") was broken with nobody answering for it; the same bargain and the same stand-off were played
four times each. Weekly usage 31 %. Seven runs of this adventure: coherence 3, 2, 3, 3, 3, 2, 3.
