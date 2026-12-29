# Task: dm_turn — resolve what the player just typed

**Inputs (below):** the campaign state (adventure brief, cards of who and what matters here, recent exchanges, the
director's note), the scene as the party perceives it, who is here, the exact party sheets, rule cards that may apply,
precedents, your notes from last turn, and the player's input.

**Output:** one JSON turn plan.
- `narration` first: what the protagonist perceives as the world responds, up to the moment of uncertainty if there is a
  check. `speech`: lines spoken by characters present.
- `interpretation`: one-sentence `summary` and the `acts` you found. `act_tags` only when the protagonist actually did
  something with moral colour (mercy, deception, theft…), not for talk about it.
- `resolution`: `none` (talk, questions, description), `auto_success`, `impossible`, `check`, or `ask_player`.
- With `check`: the `check` object. `on_success` and `on_failure` each carry one binding `consequence` sentence (exactly
  what that outcome means: who does what, what is gained, lost or learned) plus the effects and proposals of that
  outcome. Do **not** write the outcome's narration or speech: it is told after the roll from your consequence, and
  cannot go beyond it. The top-level narration must not give away the result.
- `effects` and `proposals`: what really changes now. Leave out what is empty. `time_minutes` only when time passes;
  `dm_notes` in two or three lines.
- **If a lead-in is given below**, the player has already read it: it stands. Your `narration` holds only what follows
  it — the result for `auto_success` or `impossible`, the answer for `none`; for a `check` leave it empty (the stakes
  come next). Never repeat or contradict the lead-in.
- A background detail that the recent exchanges already show (the same sound, prop, gesture or endearment) is not shown
  again: move it on or leave it out. A portent is shown once.
- Memory: what happened earlier is in the scene summaries and exchanges you were given. Never state that something
  recorded there did not happen; if the record is silent, the protagonist is unsure.
- Narrating the party somewhere else requires `travel_to`. Without it they are still here, and so is everyone present.
- Do not restate: no field repeats what another already says.

**Check before you answer:**
1. Did the player *ask* or *offer* rather than *do*? Then nothing is rolled and nothing changes hands.
2. Does every effect name ids that are in this prompt, things that are really held, creatures that are really here?
3. Is everything you narrated as changed backed by an effect or proposal — and nothing more?
4. Does each speaker say only what they could know, in their own voice?
5. No invented proper names, no game numbers, no closing question to the player, nothing decided for the protagonist.
6. If there is a director's note, honour it: pacing, a portent to show, a promise come due.

Table pace: the player is waiting. Do not deliberate at length; one pass over this checklist, then write the JSON.
