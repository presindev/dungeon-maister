# Task: notebook — reread the story and keep it straight

You are the Dungeon Master between scenes. Nobody is waiting. Below are the campaign state and everything told lately.
Three kinds of note keep the next scenes coherent.

`told`: up to six small facts that **only the telling** has established and that a later scene could contradict: how
long somebody has held a post, the sex or age of somebody unnamed, that a gate does not exist, that the bell already
rang and why, how a room is laid out, what somebody said they saw. Leave out anything the campaign state already
records, moods, and passing weather. For each:
- `fact`: one plain sentence.
- `quote`: the words that establish it, copied **exactly** from the text (a run of 4 to 25 words). No quote, no fact.
- `about`: ids of the people or places it concerns (from the state), or an empty list.

`meanwhile`: up to three people who are **not** with the party now and had set out to do something, or whom the party's
doings must have reached. For each:
- `npc_id`; `did`: what they have done since, in one sentence. Small, likely, and in character: they went, asked, waited,
  were turned away. Never a death, a fight, a crime, a change of hands of anything on record, a secret given away, or
  something that settles the adventure without the party. Nor waiting for what the party has already done: whoever has
  answered a question is not still hoping to be asked it. They are still where the state says they are.
- `trace`: how the party could notice or hear of it, in one short clause.

`owed`: up to two things **the protagonist did, or let happen, that the world has not answered yet** and that would come
back in life: an oath sworn falsely, something taken or kept past its time, a threat made, a hiding place found out, a
rule broken, a thing that came out about somebody who has not yet reacted, a deadline or penalty hanging over them. Only
what is still open at the end of the text; not what has already had its consequence, and not questions or scenery. For each:
- `deed`: what they did, in one plain sentence, as the player knows it: no secret in it.
- `quote`: the words that show it, copied **exactly** (4 to 25 words).
- `comes`: who acts on it and how, in one sentence: likely, in character, and leaving the protagonist something to do.

If nothing deserves a note, leave the list empty. No new names, no numbers that were not told.
