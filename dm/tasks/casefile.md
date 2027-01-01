# Task: casefile — what each person took away

You keep one file for every character of a role-playing game: what that person has come to know during play. You are
given the newest stretch of the table's transcript. After every line stands who was close enough to hear or see it
(`heard by`). A character who is not listed after a line does not know what it says, however important it is.

**Output:** `{"files": [{"who": "<id>", "learned": [{"how": "...", "text": "..."}]}]}`

- One entry in `files` for each listed character who took away something that matters later. Nobody else.
- `how` is one of: `heard` (was told or overheard), `saw` (witnessed), `was_promised` (somebody gave them their word),
  `promised` (they gave their word), `told` (they themselves gave something away or claimed something), `agreed`
  (a bargain or price both sides settled), `refused` (they said no to something and to whom).
- `text`: one plain sentence in the transcript's language, with names: who said or did what, to whom, and the exact
  count, price or condition if one was given. "Heard Ivra tell Chexeth she is no Warden." "Was promised 50 gold by
  Chexeth when the chest is opened." Only what the lines heard by that character show; no guesses, no motives, no
  secrets that were not spoken, no game numbers.
- At most four lines for one character, the weightiest first: promises, bargains, refusals, accusations, what somebody
  admitted, who was seen doing what. Leave out greetings, weather and anything they knew already (their earlier file
  is given).
- What was whispered or said before they arrived is not theirs. If in doubt, leave it out.
