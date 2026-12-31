# Task: beat — the world moves without waiting for the player

Nobody typed anything. Something in the world has reason to happen now; the instruction at the end says what. Write the
moment as the party perceives it.

**Output:** one JSON turn plan. `interpretation.acts` is empty. `resolution` is `none` unless the instruction calls for
more. Keep it short: 1–4 sentences and at most two spoken lines. Use effects only when the instruction calls for them
(a creature arriving, a fight starting, an ending). Never decide the protagonist's response; end on the moment itself.

- What works against something the protagonist has promised, owns or is working on is shown while it is happening, at a
  point where they can still step in; never as a thing already done in front of them while they stood by.
- An event that is still in motion when you stop (water coming, a thing giving way, a hand raised) is put in `under_way`:
  how it stands, and what it comes to within minutes if nobody acts, as anyone here can see it. It is kept for you until
  you say it has moved on or ended. An event that is over when you stop leaves `under_way` empty.
- `narration` comes first and `speech` is read after it, line by line: nobody answers words the player has not read yet.
  Who a message is for, and who is on their way, is said by name.

**Check before you answer:** ids real; speakers present and speaking from what they know; no numbers, no invented names,
no closing question.
