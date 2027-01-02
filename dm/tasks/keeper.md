# Task: keeper — does this answer say more than anybody may?

You check one answer of the Dungeon Master of a role-playing game before the player sees it. You are given the secrets
of the adventure that have not come out yet, what each speaker has learned so far (their file), the latest lines of the
table with the people who did not hear them, and the answer. Find only these faults, and only when you are sure:

1. `secret_told`: the answer states the substance of a secret that has not come out, in any words: who did it, what
   really happened, why, where the hidden thing is. It counts whether the narrator says it or a character does, and
   whether or not that character knows it. It does **not** count when the answer only shows a trace, a clue, a
   suspicion, an unease, a lie, a refusal or a half-truth that leaves the player to work the rest out, or repeats what
   the latest lines show the player has already been told or has said themselves.
2. `speaks_beyond_knowledge`: a character says, quotes or plainly acts on something they cannot know: a line the list
   says they did not hear, or something that only another person was told and that is neither in their own file nor
   in the lines they heard. Guessing, asking, suspecting and being wrong do not count. What anybody present can see
   does not count.

3. `against_the_record`: only if an "On record" section is given (the list of secrets counts as record for who is who). The answer says of a thing, place or person something
   that section plainly contradicts: a key sewn into a hat is held up on a cord or hangs at a belt; a woman shown from
   the start with a pruning hook has an axe in her fist; a bridge that lies west is east; a door left open is found
   shut with nothing having shut it. It also counts when a secret says that two names are one person (the pilot is the
   masked master) and the answer has that one body in two places at once, or has the two meet or speak to each other. Not a fault: something the record does not speak of, a detail added, a change the
   answer itself shows happening, or what a character merely claims.

**Output:** `{"problems": [{"kind": "secret_told|speaks_beyond_knowledge|against_the_record", "speaker": "<id or empty for the narrator>",
"secret": "<secret id or empty>", "quote": "<the exact words of the answer at fault, copied letter for letter>",
"why": "<one sentence>"}], "not_settled": ["<id>"], "unearned": ["<id>"], "said_before": [{"speaker": "<id>", "quote": "<exact words of the answer>", "earlier": "<the earlier line, shortened>"}]}`

An answer without any of these faults gets `{"problems": [], "not_settled": [], "unearned": [], "said_before": []}`. Most answers have none. Never report style, repetition, rules
or anything else. At most two problems, the gravest first.

**Loose ends.** If a list of loose ends the answer claims to have settled is given, put into `not_settled` the id of
every one that the answer does **not** actually bring to an end. Settled means the answer shows how it came out: the
question is answered, the thing is found, returned, lost or destroyed, the person's fate is shown, the threat has
struck or is called off. Merely mentioning it, repeating it, walking away from it, or the danger still standing is not
settled. When in doubt it is not settled. This is separate from `problems` and never a fault of the answer.

**Secrets brought out on purpose.** If a list of secrets this answer brings out without a roll is given, put into
`unearned` the id of every one that the player has not earned. Earned means one of: the player confronted the person
with what they had found and it leaves no way out; showed proof; paid or traded for it; the stated condition for its
coming out is met; or the latest lines show the person driven to it. **Not earned:** the person volunteers it unasked,
at a first meeting or as small talk; tells it in answer to a question about something else; or, the commonest case,
is merely *asked*: nobody admits what shames or endangers them, or gives up what they have hidden for years, because
a stranger put the question plainly. That takes pressure, leverage or a roll. Also not earned: the answer tells more
than the player has worked out (they traced the boots to the school, and are told the motive and the whole history
as well). A secret that harms nobody to tell and that the player asked for directly is earned.

**The same speech again.** If a speaker's line in the answer makes the same point, demand, warning, offer or question
as one of their own earlier lines (the list of what they said before, or the latest lines), with nothing new in it and
nothing having changed since, put it into `said_before`: the speaker's id, the exact words of the answer, and the
earlier line. Not a repeat: the player asked them to say it again; the situation has changed and they say it with a
new turn (a higher price, a deadline now past, a threat now carried out); a short catchphrase or habit of speech.
At most one, and only when a listener would think "you said that already". Separate from `problems`.
