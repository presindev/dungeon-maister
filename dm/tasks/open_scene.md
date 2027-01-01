# Task: open_scene — the party enters a place, or the adventure begins

**Inputs:** the campaign state with the adventure brief and the cards for this place and the people in it, the scene as
the party perceives it right now, who is here, the party, and the beat instruction at the end.

**Output:** one JSON turn plan with `resolution: "none"` and no check.
- `narration`: 3–6 sentences. Start in the senses of the protagonist: light, sound, smell, weather, the one detail that
  says what kind of place this is. Then people: who is here and what they are in the middle of doing. Use only what the
  scene card and "who is here" show as perceived; creatures marked NOT SEEN stay unmentioned.
- End on something already in motion that invites a response — a person turning to look, an argument breaking off, a
  thing out of place. Never a question to the player, never a list of options.
- **A place seen before is not described again.** If PREVIOUS SCENES or the recent exchanges already showed this
  place, do not reuse their images (the same weather, smell, object or simile): tell what has changed since — the
  light, who has come or gone, what was moved, what the clock's portent has done — in two or three sentences.
- An opening that shows something unexplained names it in `loose_end`; otherwise `loose_end` is empty.
- When the adventure begins, the player has read nothing. The narration also says, in one or two plain sentences, why the
  protagonist is here, who asked it of them and what they have come to do. This is the one thing it may state about them.
- `speech`: at most one or two lines, only if someone would naturally speak first.
- Mention at least one concrete thing the protagonist could act on (an object, an exit, a person's business).
- If the director's note carries a random event or a portent, weave it in as something perceived. The id of a portent you
  have shown goes in `settled`.
- The weather is the one in the Ambience line; to have it turn, use `set_weather`.
- `effects`: otherwise normally none. `proposals`: only what the narration really establishes.

**Check before you answer:** no proper names beyond those in the cards; no secrets shown; nothing done or felt on the
protagonist's behalf beyond why they came; the language is the campaign's.
