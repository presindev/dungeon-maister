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
- With `check`: the full `check` object. Both `on_success` and `on_failure` carry their own narration, speech, effects and
  proposals. The top-level narration must not give away the result.
- `effects` and `proposals`: what really changes now. `time_minutes`, `cited_ids`, `dm_notes`.

**Check before you answer:**
1. Did the player *ask* or *offer* rather than *do*? Then nothing is rolled and nothing changes hands.
2. Does every effect name ids that are in this prompt, things that are really held, creatures that are really here?
3. Is everything you narrated as changed backed by an effect or proposal — and nothing more?
4. Does each speaker say only what they could know, in their own voice?
5. No invented proper names, no game numbers, no closing question to the player, nothing decided for the protagonist.
6. If there is a director's note, honour it: pacing, a portent to show, a promise come due.
