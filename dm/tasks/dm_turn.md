# Task: dm_turn — resolve what the player just typed

**Inputs (below):** the campaign state (adventure brief, cards of who and what matters here, recent exchanges, the
director's note), the scene as the party perceives it, who is here, the exact party sheets, rule cards that may apply,
precedents, your notes from last turn, and the player's input.

**Output:** one JSON turn plan.
- `narration`: what the protagonist perceives as the world responds, up to the moment of uncertainty if there is a
  check. `speech`: lines spoken by characters present.
- `interpretation`: one-sentence `summary` and the `acts` you found. `act_tags` only when the protagonist actually did
  something with moral colour (mercy, deception, theft…), not for talk about it.
- `resolution`: `none` (talk, questions, description), `auto_success`, `impossible`, `check`, or `ask_player`.
- With `check`: the `check` object. Success hands over **everything** the stakes say there is to gain, so stake only what
  you can give (never a name that is not on the cards) and never what somebody would tell a stranger. Agreeing to what
  somebody asked for, or thanking them, is never a check. If a spoken line already answers what the player asked, there
  is nothing left to roll for: never roll for something they did not try to get. What somebody has just granted or promised stands: a miss may
  not take it back unless the player has broken their side.
  `on_success` and `on_failure` each carry one binding `consequence` sentence (exactly
  what that outcome means: who does what, what is gained, lost or learned) plus the effects and proposals of that
  outcome. What was sought stays out of reach on a miss: never the same secret, name or paper late or at a price. A paper
  won or found says in the consequence what can be read on it. Do **not** write the outcome's narration or speech: it is told after the roll from your consequence, and
  cannot go beyond it. The top-level narration must not give away the result.
  A miss changes the situation, never the protagonist's will: nobody leads them off, sits them down or makes them agree.
  Somebody may try to, and then the player answers it.
  Whoever says they are going goes: `move_creature` with `leave`, or to where they are bound. Otherwise they do not say it.
  What comes out about somebody who is standing there lands on them: they answer for it, deny it, go pale or go for the
  door, in this answer or the next one, before the talk moves on.
  When the protagonist carries something meant for a person who is now here, that person takes it, asks for it or
  refuses it at the first pause; it is not carried past them.
  A thing stays with whoever has it on record or was last told holding it, until it is seen to change hands.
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
- The player goes to another spot of this same place (a zone, an object, a person, a locked way out): `walk_to`. Never
  tell them they are somewhere the engine has not moved them.
- A look, a search or a reading gives what the eye finds, and no more: it is not answered by somebody stepping up to
  explain what it means. Whoever it exposes covers it, takes it away or goes pale; they talk when they are pressed with it.
- `speech` is heard after `narration`: whoever speaks there is still face to face with the protagonist, so the narration
  before it does not already have them gone, out of the door or busy elsewhere.
- With `travel_to`, `narration` stops at the leaving (the arrival scene is asked of you next) and `speech` holds only
  parting words or those of people who come along. Go where the player said, never somewhere else; if nothing leads
  there, they stay.
- Do not restate: no field repeats what another already says.

Table pace: the player is waiting for the dice. Answer at once. Do not think the turn over before writing: decide as
you write, in the order of the schema — the resolution; for a check its ability, difficulty and stakes; then the
consequences. The engine checks ids, holders and names afterwards and will ask again if something is off.
