# Story library: does a proven story make a better adventure?

Research-provisional. The library is `worldpack/stories/` (rules and sources in its README).

## 1. One card per adventure: rejected (2026-12-29)

Two dice seeds, each forged with and without one card (the rest of the hand identical); two model judges read all four
blind, in opposite orders. By chance both seeds drew the same card (`tested_town`), so this tests one card only.

- **Preference: split.** One judge would rather run the adventure with the card in both pairs, the other the one
  without in both pairs.
- **Better with the card:** payoff (5 and 5 against 4 and 4 from one judge; 4 and 5 against 4 and 4 from the other) and,
  slightly, mystery.
- **Worse with the card:** originality (3 and 2 against 4 and 4, from both judges).
- **Recognised.** Both judges named the original story, unprompted by us, in both card adventures, and in neither of
  the others. The prompt had asked for it not to be recognisable.
- **Repetition.** Both said that a player of the two card adventures would feel the second as a repeat and guess its secret.
- **Time:** 256 and 289 s with, 263 and 260 s without. No saving.

Three things carried the plot over: the summary, a hidden truth and a conflict from the same story, and its twists.

## 2. Two cards, mixed: rejected (2026-12-29)

The conflict (wants, dilemma) came from one card and the shape of the secret (hidden truth, clue ladder) from another;
the forge no longer saw summaries, concepts or twists, and was told to keep none of the original's situations or props.
Same two seeds, against the same two adventures without cards, one blind judge.

- **Recognised again.** `tested_town` + the Red-Headed League secret: Hadleyburg, "very close".
  `poisoned_spring` + the Moonstone secret: *The Moonstone*, "very close". None named for the adventures without cards.
- **Preference:** the adventure without cards in both pairs (medium and low confidence).
- **Quality:** no clear gain. One mixed adventure scored 5 for mystery and motives; the other lost on originality (3 to 4).
- **Comparison is not perfectly even:** the second mixed adventure was drawn against the first one's history, so parts of
  its hand differ from the one it was compared with.

## Decision

- Adventures are forged from the dice alone (`ForgeRequest.BuildOnStories` is off).
- Offering the DM a concept or twist during play was tried in three live sessions (76 turns, English and Spanish): eight
  offers, none visibly used, also after every twist was rewritten to stand alone. Removed.
- The 24 rewritten twists and 16 of the concepts are now rows of the dice tables (`worldpack/oracle/twists.json`,
  `themes.json`). There the forge has to use what is drawn, as one line among some twenty elements and without its story.
  One check: an adventure built with the *Fuenteovejuna* twist, read blind beside one without library material. The judge
  named the true source, but only as a "faint" resemblance; the other adventure also got two faint ones. Nothing strong
  in either, and equal total scores (25 and 25 of 30). One adventure can show a clear problem, not rule one out.

## Also seen: both first judges, in all four adventures, card or not

Two communities, contested control of water, a hidden rightful heir, an old wrong on record. Part of it is in these two
hands (a lock and a dam; "legal heir", "names an heir"), so two seeds cannot show how much is model habit.

The judges are models and the sample is tiny: this can catch a clear fault, not prove a small gain.
