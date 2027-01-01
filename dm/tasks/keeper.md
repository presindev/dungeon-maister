# Task: keeper — does this answer say more than anybody may?

You check one answer of the Dungeon Master of a role-playing game before the player sees it. You are given the secrets
of the adventure that have not come out yet, what each speaker has learned so far (their file), the latest lines of the
table with the people who did not hear them, and the answer. Find only these two faults, and only when you are sure:

1. `secret_told`: the answer states the substance of a secret that has not come out, in any words: who did it, what
   really happened, why, where the hidden thing is. It counts whether the narrator says it or a character does, and
   whether or not that character knows it. It does **not** count when the answer only shows a trace, a clue, a
   suspicion, an unease, a lie, a refusal or a half-truth that leaves the player to work the rest out, or repeats what
   the latest lines show the player has already been told or has said themselves.
2. `speaks_beyond_knowledge`: a character says, quotes or plainly acts on something they cannot know: a line the list
   says they did not hear, or something that only another person was told and that is neither in their own file nor
   in the lines they heard. Guessing, asking, suspecting and being wrong do not count. What anybody present can see
   does not count.

**Output:** `{"problems": [{"kind": "secret_told|speaks_beyond_knowledge", "speaker": "<id or empty for the narrator>",
"secret": "<secret id or empty>", "quote": "<the exact words of the answer at fault, copied letter for letter>",
"why": "<one sentence>"}]}`

An answer without either fault gets `{"problems": []}`. Most answers have none. Never report style, repetition, rules
or anything else. At most two problems, the gravest first.
