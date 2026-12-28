---
id: srd521:explore.damage-threshold
title: "Damage threshold"
intents: [break_object]
tags: []
requires: [srd521:explore.breaking-objects]
aliases: [castle wall, ship hull, superficial damage]
anchors:
  - section: srd521:sec.rules-glossary.rules-definitions.damage-threshold
    page: 180
    quote: "Any damage that fails to meet or exceed the damage threshold is superficial and doesn’t reduce Hit Points."
provenance: srd-text
status: draft
---

## Rule
A creature or object with a damage threshold is immune to all damage unless a single attack or effect deals damage equal to or greater than the threshold, in which case it takes all of that damage. Smaller amounts are superficial. Big objects such as castle walls and ships often have one (a Galley's is 20, a Keelboat's 10).

## The DM decides
Whether a large structure has a threshold and its value.

## The engine resolves
Comparing each instance of damage with the threshold.

## Common mistakes
Subtracting the threshold from the damage; it is all or nothing.
