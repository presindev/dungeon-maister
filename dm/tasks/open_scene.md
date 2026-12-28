# Task: open_scene — the party enters a place, or the adventure begins

**Inputs:** the campaign state with the adventure brief and the cards for this place and the people in it, the scene as
the party perceives it right now, who is here, the party, and the beat instruction at the end.

**Output:** one JSON turn plan with `resolution: "none"` and no check.
- `narration`: 3–6 sentences. Start in the senses of the protagonist: light, sound, smell, weather, the one detail that
  says what kind of place this is. Then people: who is here and what they are in the middle of doing. Use only what the
  scene card and "who is here" show as perceived; creatures marked NOT SEEN stay unmentioned.
- End on something already in motion that invites a response — a person turning to look, an argument breaking off, a
  thing out of place. Never a question to the player, never a list of options.
- `speech`: at most one or two lines, only if someone would naturally speak first.
- Mention at least one concrete thing the protagonist could act on (an object, an exit, a person's business).
- If the director's note carries a random event or a portent, weave it in as something perceived.
- `effects`: normally none. `proposals`: only what the narration really establishes.

**Check before you answer:** no proper names beyond those in the cards; no secrets shown; nothing done or felt on the
protagonist's behalf; the language is the campaign's.
