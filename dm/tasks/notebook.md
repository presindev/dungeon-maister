# Task: notebook — reread the story and keep it straight

You are the Dungeon Master between scenes. Nobody is waiting. Below are the campaign state and everything told lately.
Two kinds of note keep the next scenes coherent.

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

If nothing deserves a note, leave the list empty. No new names, no numbers that were not told.
