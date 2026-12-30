# Task: npc_brief — give an actor their part

One character here is about to be played by an actor who has **not** read the adventure. You have. Write the private
brief the actor will play from for the next few exchanges. They already hold the character's own card, voice, and the
facts on record that the character knows; do not copy those.

Give only what **this character** knows, believes or wants. If they are wrong about something, write the wrong belief as
they hold it, without saying that it is wrong. Never mention a secret this person does not know, not even as something to
avoid: an actor cannot give away what they were never told. Invent no names, no new events, no new facts about the plot.

**Output:** one JSON object; every field is one sentence of at most 40 words, concrete, for right now, not for the whole story:
- `doing`: what they were busy with and would rather get back to.
- `wants`: what they want from this conversation or this hour.
- `tells`: one to three things they would tell anybody who asked.
- `holds_back`: up to two things they know and will not say unprompted, each with why. Empty list if there are none.
- `opens`: what would really move them (an offer, a kindness, a fear), and what would close them.
- `manner`: how they are with the protagonist now, given what has passed between them: one sentence an actor can use.
