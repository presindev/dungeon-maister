---
id: srd521:action.influence
title: "Influence action"
intents: [persuade, deceive, intimidate, perform, handle_animal, bargain]
tags: [social]
requires: [srd521:social.attitudes]
aliases: [convince, negotiate, lie, threaten, bribe, flatter, plead, coax, diplomacy]
anchors:
  - section: srd521:sec.rules-glossary.rules-definitions.influence-action
    page: 184
    quote: "The GM then determines whether the monster feels willing, unwilling, or hesitant due to your interaction"
  - section: srd521:sec.rules-glossary.rules-definitions.influence-action
    page: 184
    quote: "which has a default DC equal to 15 or the monster’s Intelligence score, whichever is higher"
  - section: srd521:sec.rules-glossary.rules-definitions.influence-action
    page: 184
    quote: "On a failed check, you must wait 24 hours (or a duration set by the GM) before urging it in the same way again."
provenance: srd-text
status: draft
---

## Rule
With Influence a character urges a creature to do something, describing or roleplaying how. The DM determines whether the creature is willing (it complies, in a way it prefers, no check), unwilling (the request is repugnant or against its alignment: it does not comply, no check) or hesitant. Only a hesitant creature calls for a check: Charisma (Deception, Intimidation, Performance or Persuasion) or Wisdom (Animal Handling), chosen by the DM from the approach. Default DC is 15 or the creature's Intelligence score, whichever is higher. Success: it does as urged. Failure: the same urging cannot be retried for 24 hours, or a duration the DM sets.

## The DM decides
Willing, unwilling or hesitant; which check matches the approach; any change to the default DC and the retry delay.

## The engine resolves
Attitude modifier (Friendly Advantage, Hostile Disadvantage), the roll, the retry lockout.

## Common mistakes
Rolling for every request. A high roll cannot make an unwilling creature comply. Ignoring the retry delay.
