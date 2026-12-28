---
id: srd521:action.ready
title: "Ready action"
intents: [ready_action, ambush]
tags: [in_combat]
requires: [srd521:action.reactions]
aliases: [wait, prepare, hold action, trigger, delay, overwatch]
anchors:
  - section: srd521:sec.rules-glossary.rules-definitions.ready-action
    page: 186
    quote: "First, you decide what perceivable circumstance will trigger your Reaction."
  - section: srd521:sec.rules-glossary.rules-definitions.ready-action
    page: 187
    quote: "you can either take your Reaction right after the trigger finishes or ignore the trigger"
  - section: srd521:sec.rules-glossary.rules-definitions.ready-action
    page: 187
    quote: "holding on to the spell’s magic requires Concentration, which you can maintain up to the start of your next turn"
provenance: srd-text
status: draft
---

## Rule
Ready lets a creature act later with its Reaction, before the start of its next turn. It names a perceivable trigger and either the action it will take or a move up to its Speed. When the trigger occurs it can take the Reaction right after the trigger finishes, or ignore it. A readied spell must have a casting time of an action; it is cast as normal (resources spent) and held with Concentration until released; if Concentration breaks, the spell dissipates.

## The DM decides
Whether the stated trigger is perceivable and whether it has occurred.

## The engine resolves
Storing the trigger, spending the Reaction, the held spell's Concentration.

## Common mistakes
Readying both a move and an action. Readying a Bonus Action spell. Letting a readied attack use Extra Attack: that feature works on the creature's own turn.
