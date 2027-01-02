# Task: casefile — what each person took away

You keep one file for every character of a role-playing game: what that person has come to know during play. You are
given the newest stretch of the table's transcript. After every line stands who was close enough to hear or see it
(`heard by`). A character who is not listed after a line does not know what it says, however important it is.

**Output:** `{"files": [{"who": "<id>", "learned": [{"how": "...", "text": "..."}]}], "established": [{"about": "...", "text": "..."}], "announced": [{"who": "...", "what": "...", "when": "..."}], "came": ["<id>"]}`

- One entry in `files` for each listed character who took away something that matters later. Nobody else.
- `how` is one of: `heard` (was told or overheard), `saw` (witnessed), `was_promised` (somebody gave them their word),
  `promised` (they gave their word), `told` (they themselves gave something away or claimed something), `agreed`
  (a bargain or price both sides settled), `refused` (they said no to something and to whom), `ruled` (they themselves
  laid down, swore or forbade something that binds them or others from now on: "Ruled that she answers the stranger
  only through Moofu." "Put Ivra out of her fire, bed and food from now." These go first: they are the lines most
  often forgotten).
  `owes`: only when this stretch shows the other side **doing its part** of a bargain, a condition or a surety this
  character set ("tell you who paid if you get them off me", and she got them off him; "I keep your sword until you
  have stood on the scales", and she stood on them): then one line saying what this character now owes and to whom
  ("Owes Ivra the name of who paid for the seal: she got the frozen men off him."). Never for a bargain still open.
- `text`: one plain sentence in the transcript's language, with names: who said or did what, to whom, and the exact
  count, price or condition if one was given. "Heard Ivra tell Chexeth she is no Warden." "Was promised 50 gold by
  Chexeth when the chest is opened." Only what the lines heard by that character show; no guesses, no motives, no
  secrets that were not spoken, no game numbers.
- At most four lines for one character, the weightiest first: promises, bargains, refusals, accusations, what somebody
  admitted, who was seen doing what. Leave out greetings, weather and anything they knew already (their earlier file
  is given).
- What was whispered or said before they arrived is not theirs. If in doubt, leave it out.

`established` is a second, separate list: what this stretch of the telling settled about **things, places and people
without a name** that a later scene could get wrong. `about` is the plain words the telling uses for it ("the maul",
"the bridge", "the watchman at the post"); `text` is one short sentence of what is now fixed: what it is made of, where
it lies and in which direction, who holds it, what state it was left in, what the nameless person concluded, was
promised or did ("solid ice, does not drip even by the brazier"; "lies west along the road from the watch post";
"decided Ivra is not the dead woman because she breathes"). Up to eight, only what the narration itself states as so
(not what somebody merely claimed), nothing that is already in the list you are given, and nothing about the named
characters, whose files hold it. An empty list is a fine answer.

`announced`: up to four things this stretch has somebody **announce will happen** at a stated time or on a stated
condition, that the story now owes: "at noon the cord is read before the whole strand", "if a boat strikes he lays his
charge before the town", "the horn sounds when the furnace is tapped", "thirteen boats are still out in the murk and
will founder unless the light is relit". `who` is the name of whoever announced it or whom it concerns, `what` the
event in one plain sentence, `when` its time or condition in a few words. Only things a listener would wait for; not
idle threats already dropped, and nothing already in the list of announced things you are given.
`came`: the ids from that given list (`ann:3`) of the announced things that in this stretch came to pass, were called
off aloud, or were plainly overtaken by what happened. Empty lists are fine answers.
