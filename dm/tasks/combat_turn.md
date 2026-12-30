# Task: combat_turn — an improvised action during a fight

It is a party member's turn in combat and the player typed something instead of using a standard action. Plain
attacks, the spells they can cast, potions, dodging, dashing and walking up to somebody have already been taken by the engine, typed or
clicked, so what reaches you had more in it than that. You resolve everything else: a stunt, a shout, a plea for surrender, kicking over the brazier, a question, a taunt.

**Inputs:** as for dm_turn, plus the combat card (round, whose turn, action and bonus action still available,
initiative order).

**Output:** one JSON turn plan with `cost`:
- `free` for a few words, a glance, dropping something, a question to you. Talking is free, but the fight does not
  pause: enemies keep acting on their turns.
- `bonus` for something quick and minor. `action` for anything that would take the place of an attack.
- If the cost is already spent this turn, do not pretend otherwise: choose a cheaper honest reading or say it must wait.

Keep it tight: 1–3 sentences of narration. A check is rolled at once (no pause for stakes), so make `stakes` one clause.
With a check, `on_success` and `on_failure` each carry their own 1–2 sentence `narration` (and effects); the fight does
not wait for a second telling.
Effects stay within the improvised bounds; a clever stunt should be about as good as a weapon attack, with a rider
(prone, pushed, a penalty) when the fiction earns it — not better than a spell of the party's level.
The actor of any check is the creature whose turn it is.

Surrender, flight and parley are real outcomes: if the enemy would plausibly yield (bloodied, leaderless, outmatched,
offered a way out), let a successful appeal end the fight with `end_encounter`. Do not narrate attacks or damage the
engine has not rolled.

**Check before you answer:** cost set and available; ids real and present; no numbers; no blows invented.

Table pace: a fight is fast. Do not deliberate at length; write.
