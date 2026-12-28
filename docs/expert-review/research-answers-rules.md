# Research answers — interview sections B (Q4–Q9) and C

**Status: research proposal, not expert review.** Written by a research agent on 2026-12-28 because the expert interview ([INTERVIEW.md](INTERVIEW.md)) was never answered and the owner asked for researched best answers that are easy to replace later.

- Nothing here approves a vocabulary, a rule fact, a rulepack or a gameplay behavior. No gate in [gates.json](gates.json) changes because of this file.
- Section C questions are in [`evals/rules-questions-research.json`](../../evals/rules-questions-research.json). They are **community-sourced, not expert-supplied**, and must never be attributed to the expert.
- Every answer has a stable ID (`RB-Q4` … `RB-Q9`, and `RB-Q7-*` for the content set). If the expert answers later, set that answer's **Status** line to `superseded by expert answer <date>` and record the difference; do not silently rewrite it.

## How to read the evidence labels

| Label | Meaning |
| --- | --- |
| **[SRD p.N]** | Text of the pinned `manuals/SRD_CC_v5.2.1.pdf`, printed page N. Read directly from the PDF for this report. |
| **[Official]** | Wizards of the Coast publication other than the SRD: errata pages, Sage Advice Compendium, conversion guide, D&D Beyond articles. |
| **[Community]** | Widely held reading on RPG Stack Exchange, D&D Beyond forums or similar. Not authoritative. |
| **[Judgement]** | This report's own recommendation. |

Confidence: **high** = stated in SRD text read for this report; **medium** = follows from the text but needs an interpretation or a design choice; **low** = contested, or based on sources not fully verified.

What was and was not checked: the SRD and the conversion guide were text-extracted from the pinned PDFs and read (Playing the Game, Rules Glossary, the four recommended classes, origins, feats, weapons, armor, spellcasting rules, every recommended spell and monster). The Sage Advice Compendium, the errata hub and the SRD landing page were fetched on 2026-12-28. Third-party licences in Q5 marked "verify" were not confirmed at source. Statements about what the 2014 rules said come from the official conversion guide where it speaks, and otherwise from memory of the 2014 text; the 2014 books were not re-read.

---

## Q4 — Is SRD 5.2.1 a sensible foundation? What does it exclude?

**ID:** RB-Q4 · **Status:** research-proposed · **Confidence:** high (scope facts), medium (experience judgement)

### Recommended answer

Yes. Use SRD 5.2.1 as the only mechanical corpus for the first release. It contains the complete general rules of the 2024 revision, and it is the only version of those rules the project may legally encode and redistribute (CC-BY-4.0). What it lacks is breadth of content and almost all Dungeon Master guidance. Neither gap blocks a level 1–5 game.

### What the SRD contains

Read from the pinned PDF:

- All general mechanics: D20 Tests, the twelve actions, social interaction and attitudes, exploration, vision and light, hiding, travel, combat, damage, death and resting [SRD pp.5–18], plus the full Rules Glossary including all 15 conditions [SRD pp.176–191].
- Character creation, levels 1–20, multiclassing [SRD pp.19–27].
- All 12 classes, each with **exactly one subclass** [SRD pp.28–82].
- 9 species, 4 backgrounds, 4 Origin feats, 2 General feats, 4 Fighting Style feats, 7 Epic Boons [SRD pp.83–88].
- The full weapon table (38 weapons) with all 8 mastery properties, all armor, tools, gear, mounts, hirelings, crafting [SRD pp.89–103].
- 339 spells [SRD pp.104–175], magic items [SRD pp.204–253], and about 330 stat blocks [SRD pp.254–364].
- A small "Gameplay Toolbox": travel terrain, curses and contagions, environmental effects, fear and mental stress, poisons, traps, and the encounter XP budget [SRD pp.192–203].

### Missing content (data, not rules)

The right-hand column is from general knowledge of the commercial books, not checked for this report.

| Area | What the SRD has | What the commercial books add |
| --- | --- | --- |
| Subclasses | 1 per class: Berserker, Lore, Life, Land, Champion, Open Hand, Devotion, Hunter, Thief, Draconic, Fiend, Evoker | Several more per class |
| Backgrounds | Acolyte, Criminal, Sage, Soldier | A dozen more |
| Origin feats | Alert, Magic Initiate, Savage Attacker, Skilled | Tough, Lucky, Healer, Tavern Brawler and others |
| General feats | Ability Score Improvement, Grappler | Great Weapon Master, Sharpshooter, War Caster, Sentinel, Polearm Master, Dual Wielder and many more |
| Fighting styles | Archery, Defense, Great Weapon Fighting, Two-Weapon Fighting | Dueling, Protection and others |
| Species | Dragonborn, Dwarf, Elf, Gnome, Goliath, Halfling, Human, Orc, Tiefling | Aasimar (named as excluded on the SRD page) |
| Spells | 339, some renamed (Hideous Laughter, Floating Disk, Tiny Hut) | Named-wizard spells and some staples; for example the SRD has no Armor of Agathys, Cloud of Daggers or Thunderous Smite |
| Monsters | Generic fantasy bestiary | Product-identity monsters (the SRD page names the Beholder), named villains, settings |
| Lore | None | Pantheons, planes, published settings |

Consequences worth knowing before design:

- **Two-weapon fighting tops out early.** The Dual Wielder feat is absent, so the Light property plus Nick is the whole system. This is a simplification the SRD gives for free.
- **No War Caster.** A caster holding a weapon and a Shield has no feat that fixes Somatic components. If the engine tracks hands, this bites Clerics; see Q8.
- **Feat choice at level 4 is two options.** "Ability Score Improvement or Grappler" is thin. An extension to level 5 that wants real feat choice needs original feats or a second licensed source.

### Missing general mechanics

The core rules are complete. The gaps are in refereeing structure, most of which lives in the 2024 Dungeon Master's Guide and is not in the SRD:

1. **Adjudicating improvised actions.** The SRD gives one paragraph ("the Game Master tells you whether that action is possible and what kind of D20 Test you need to make") and the Typical Difficulty Classes table [SRD pp.6, 10]. This game's central promise sits exactly here, so the project must write its own adjudication policy. That is section D of the interview, not a rules lookup.
2. **Social structure beyond one roll.** Attitudes and the Influence action exist [SRD pp.10–11, 184]. There is nothing on negotiation over several exchanges, changing an attitude durably, morale, loyalty or reputation.
3. **Dungeon dressing.** Breaking objects, locks (DC 15) and traps are covered [SRD pp.94, 177–178, 199–201]. Secret-door procedures and random encounters are not.
4. **Chases, mass combat, strongholds.** Absent. Crafting and hirelings are present [SRD pp.102–103].
5. **Rewards.** XP per monster and level thresholds exist [SRD p.23]. Treasure-by-level tables and guidance on non-combat XP are absent; magic item values by rarity are present [SRD p.205].
6. **Companion or sidekick rules.** Absent. Companions must be full characters or stat-block NPCs.

### Sources

- SRD 5.2.1, pinned PDF, pages as cited.
- [SRD landing page](https://www.dndbeyond.com/srd): 5.2.1 published 2025-05-01, CC-BY-4.0, irrevocable; lists what 5.2 added over 5.1 and that it removed Half-Elf, Half-Orc and "Between Adventures". [Official]
- [Converting to SRD 5.2.1](../../manuals/converting-to-srd-5.2.1.pdf), pinned. [Official]

### Implementation consequences

- Treat "SRD 5.2.1" as a closed catalogue. Any rule element the DM model mentions that is not in the catalogue is either original content (labelled) or an error.
- Budget original design work for items 1 and 2 above. They are the product, and no source supplies them.
- Keep class, feat and subclass data extensible: the SRD's one-subclass-per-class shape will otherwise leak into the schema.

---

## Q5 — Which additional sources would materially improve it?

**ID:** RB-Q5 · **Status:** research-proposed · **Confidence:** medium

### Recommended answer

Add three official reference sources for *checking* rules, one openly licensed DM-craft source for *reuse*, and keep everything else as reading for humans. Do not encode text from any source whose licence does not allow it.

| # | Source | Kind | Use it for | Licence / compatibility |
| --- | --- | --- | --- | --- |
| 1 | [SRD 5.2.1](https://www.dndbeyond.com/srd) (pinned) | Rules | The only encoded rules corpus | CC-BY-4.0. Attribution required. |
| 2 | [Player's Handbook errata](https://www.dndbeyond.com/sources/dnd/sae/players-handbook), [DMG errata](https://www.dndbeyond.com/sources/dnd/sae/dungeon-masters-guide), [Monster Manual errata](https://www.dndbeyond.com/sources/dnd/sae/monster-manual) | Official corrections | Detect where the pinned SRD is now out of date (see Q6) | Not CC. Record the *fact* of a correction and apply it as a labelled patch; do not copy text. |
| 3 | [Sage Advice Compendium](https://www.dndbeyond.com/sources/dnd/sae/sage-advice-compendium) | Official clarification | Tie-breaks for ambiguous SRD text; evaluation references | Not CC. Cite and paraphrase. Calls itself the home of official rulings. |
| 4 | [Converting to SRD 5.2.1](https://media.dndbeyond.com/compendium-images/srd/guide/converting-to-srd-5.2.1.pdf) (pinned) | Official migration guide | The authoritative list of what changed from 2014; source for Q9 | Check its own terms before redistribution. |
| 5 | [D&D Beyond Basic Rules (2024)](https://www.dndbeyond.com/sources/dnd/free-rules) | Rules, free to read | Human cross-reading; has "The Basics" and "DM's Toolbox" chapters the SRD lacks | Not CC. Reference only. |
| 6 | 2024 *Player's Handbook*, *Dungeon Master's Guide*, 2025 *Monster Manual* | Rules and DM craft | Knowing what players expect that the SRD omits; DMG chapters on running the game | Commercial. Buy for the team. Never encode. |
| 7 | [Lazy GM's Resource Document](https://slyflourish.com/lazy_gm_resource_document.html) (Michael Shea) | DM craft | Session structure, secrets and clues, improvised NPCs, strong starts | Its page states CC-BY-4.0. System-neutral advice; no rules conflict. |
| 8 | [RPG Stack Exchange, tag `dnd-5e-2024`](https://rpg.stackexchange.com/questions/tagged/dnd-5e-2024) | Commentary | Real question wording; reasoning that cites rules text | CC-BY-SA for posts. Not authoritative. Check the edition tag on every post. |
| 9 | *The Monsters Know What They're Doing* (Keith Ammann) | Commentary | Enemy tactics per stat block, for monster AI | Commercial book and blog. Mostly written for 2014 stat blocks; re-derive against 2025 blocks. |
| 10 | [Black Flag Reference Document](https://koboldpress.com/bfr-reference-doc) (Kobold Press) | Third-party rules | Extra monsters and subclasses if SRD breadth becomes the bottleneck | Reported as ORC or CC-BY-4.0: **verify**. It is its own 5e-derived system; every import needs conversion. |
| 11 | SRD 5.1 (2014 rules) | Rules, older version | A labelled *negative* corpus for evaluation ("tempting wrong version") | CC-BY-4.0. Must never be enabled as live rules. |

### Rationale

- The SRD is the only rules text the project may ship. Everything else is either a checking aid or inspiration.
- The errata and Sage Advice pages matter more than usual here, because the pinned SRD predates at least one errata batch (Q6).
- DM craft is where the SRD is empty and where this game lives. Section F of the interview is the right place to choose those sources in depth; item 7 is listed here because its licence allows actual reuse.
- Third-party rules content is deliberately last. Each import creates conversion and balance work, and none is needed for levels 1–3.

### Implementation consequences

- The source registry in `manuals/README.md` needs a column for *role* (encoded corpus, official patch, clarification, commentary, inspiration) and one for *permitted use*.
- Retrieval must never mix roles. A Sage Advice paraphrase can support an evaluation reference; it is not an SRD fact.
- Store SRD 5.1 material, if it is ever added, in a separate store that the runtime cannot reach.

---

## Q6 — Resolving disagreements between sources

**ID:** RB-Q6 · **Status:** research-proposed · **Confidence:** high (the SRD-side facts below were each checked against the PDF); medium (the precedence order is a proposal)

### Recommended answer

Adopt this precedence, highest first, and record which level decided each ruling:

1. **Specific beats general inside the SRD.** The SRD states this itself: "When an exception and a general rule disagree, the exception wins" [SRD p.5].
2. **Pinned SRD 5.2.1 text.** The Rules Glossary definition governs when a chapter summary is shorter. Example: the Actions table says Dodge gives Disadvantage to attacks against you [SRD p.10]; the glossary adds "if you can see the attacker" [SRD p.181]. Use the glossary.
3. **Official errata published after the pinned version**, applied as a *named, versioned patch set* that the owner approves. Never edit the pinned PDF or pretend the SRD says it.
4. **Sage Advice Compendium**, for interpretation only. It states that the DM has the final say and that public statements by staff elsewhere are advice, not official rulings.
5. **Project rulings**, written down, versioned, labelled as house interpretation.
6. **Community consensus** informs level 5. It never decides on its own.

### Corrections that apply to the selected version right now

The SRD landing page says SRD 5.2 already included second-printing errata at release. The Hide and Grappling wording in the pinned PDF matches the corrected text on the errata page, which is consistent with that. The D&D Beyond changelog then lists a later batch (dated 2026-10-19 there; the errata page itself shows "Last Updated: Oct 7, 2026") with three Player's Handbook changes. Comparing those with the pinned PDF:

| Item | Pinned SRD 5.2.1 says | Current errata says | Proposed handling |
| --- | --- | --- | --- |
| Stabilizing a Character | Help action on "a creature with 0 Hit Points", no distance [SRD p.18] | Adds "within 5 feet" | Patch `errata-2026-10/stabilize-range`. Low risk. |
| Flaming Sphere school | Description says Conjuration [SRD p.132]; the Wizard spell list says Evocation [SRD p.80]. The SRD contradicts itself. | Evocation | Patch. Matters for the Evoker's Evocation Savant and Sculpt Spells. |
| Pseudodragon Sting | Older wording | Reworded: sleep ends on damage or when a creature within 5 feet wakes it | Out of the first content set. Note only. |

A fourth item needs no patch but shows why level 2 matters: the conversion guide says Stunned creatures "can now move" and Sage Advice says this is intended. The SRD text agrees, because Stunned no longer sets Speed to 0 [SRD p.189].

### Sources that must not be treated as authoritative

- **Anything written for the 2014 rules**: the 2014 Player's Handbook, SRD 5.1, pre-2024 Sage Advice, and most wiki, video and forum content older than late 2024. This is the largest source of wrong answers; see Q9.
- **Designer social-media posts and interviews.** Sage Advice itself says these are advice, not rulings.
- **Unearthed Arcana playtest packets.** Rules that were tested and not published are widely remembered as real.
- **Fan wikis that reproduce non-SRD text**, and aggregator sites that blend editions without tagging them.
- **Videogame adaptations.** They change rules freely, and players will assume those changes are D&D.
- **Language-model memory**, including this report's author. Training data is dominated by 2014-era text. Every answer must be retrieved, not recalled.

### Sources

- SRD p.5 (exceptions), pp.10, 181 (Dodge), p.18 (stabilizing), pp.80, 132 (Flaming Sphere), p.189 (Stunned).
- [Player's Handbook errata](https://www.dndbeyond.com/sources/dnd/sae/players-handbook), fetched 2026-12-28: lists the entries above plus the earlier Hide and Grappling corrections. [Official]
- [D&D Beyond changelog](https://www.dndbeyond.com/changelog): entry describing the three errata changes. [Official]
- [Sage Advice Compendium](https://www.dndbeyond.com/sources/dnd/sae/sage-advice-compendium), "Official Rulings" and the Stunned entry. [Official]
- [SRD landing page](https://www.dndbeyond.com/srd): "SRD 5.2 already includes all second-printing errata as of its release." [Official]

### Implementation consequences

- Add a `rulesPatches` layer above the SRD-derived facts. Each patch has an ID, the official source URL, the date read, the affected fact IDs and an approval record. Campaigns pin SRD version *and* patch-set version.
- Every ruling the engine or DM emits should carry its authority level (1–5 above). That makes expert review and later replacement cheap.
- Add an evaluation check that fails when an answer cites a 2014-only concept (see the Q9 list for the trigger terms).
- Re-read the three errata pages at each release and diff them; the pinned SRD will keep ageing.

---

## Q7 — First playable content set, levels 1–3 (extendable to 5)

**ID:** RB-Q7 · **Status:** research-proposed · **Confidence:** high that every listed item is in SRD 5.2.1 and that the listed dependencies are real; medium that this is the *best* set

### Recommended answer in one paragraph

Ship **4 classes** (Fighter/Champion, Rogue/Thief, Cleric/Life Domain, Wizard/Evoker), **5 species** (Human, Dwarf, Elf, Halfling, Orc), **all 4 backgrounds** and their **4 Origin feats**, the **4 Fighting Style feats**, **35 weapons with all 8 mastery properties**, **all armor**, **40 spells** (13 cantrips, 19 level 1, 8 level 2), **39 monsters** from CR 0 to 3, all **15 conditions**, all **12 actions**, and the exploration and social rules listed below. The set is closed: every spell a listed monster casts, every feat a background grants and every spell a species trait grants up to level 3 is in the set.

Why this quartet: the SRD's own four backgrounds are Acolyte, Criminal, Sage and Soldier, which map one-to-one onto Cleric, Rogue, Wizard and Fighter. Between them the four classes exercise every core subsystem (weapon attacks and mastery, skills and stealth, prepared divine casting, spellbook arcane casting) while avoiding the most expensive class mechanics in the SRD: Wild Shape, Pact Magic with Invocations, Metamagic, the Monk's bonus-action economy and Bardic Inspiration.

### RB-Q7-CLASS — Classes and what each drags in

Subclasses arrive at level 3 for these classes, and the SRD has one per class, so there is no subclass choice to make.

| Class (subclass) | Features, levels 1–3 | Rules it requires | Added at levels 4–5 |
| --- | --- | --- | --- |
| **Fighter (Champion)** [SRD pp.47–49] | Fighting Style feat; Second Wind (2 uses, 1 back per Short Rest); Weapon Mastery (3 weapons, swap 1 per Long Rest); Action Surge (not usable for the Magic action); Tactical Mind (spend Second Wind to add 1d10 to a failed check, not expended if it still fails); Improved Critical (19–20); Remarkable Athlete | All 8 mastery properties; critical-hit range as a per-character value; Advantage on Initiative; movement without provoking Opportunity Attacks after a crit; conditional resource use | Feat (ASI or Grappler); Extra Attack; Tactical Shift |
| **Rogue (Thief)** [SRD pp.61–64] | Expertise ×2; Sneak Attack 1d6 → 2d6; Thieves' Cant; Weapon Mastery (2); Cunning Action (Dash, Disengage, Hide as a Bonus Action); Steady Aim; Fast Hands; Second-Story Work | Hide action and Invisible condition; ally-within-5-feet test; "once per turn" not "once per round"; Thieves' Tools with tool-plus-skill Advantage; Climb Speed; jump distance from Dexterity; Utilize and item Magic action as a Bonus Action | Feat; Cunning Strike (Poison, Trip, Withdraw); Uncanny Dodge |
| **Cleric (Life Domain)** [SRD pp.36–40] | Spellcasting (3 cantrips, 4 → 6 prepared, change any on Long Rest); Divine Order (Protector or Thaumaturge); Channel Divinity ×2 (Divine Spark, Turn Undead); Disciple of Life; Life Domain spells always prepared (Aid, Bless, Cure Wounds, Lesser Restoration); Preserve Life | Slots; prepared and always-prepared lists; Holy Symbol focus; Verbal, Somatic, Material components; Concentration; Frightened plus Incapacitated with forced fleeing; healing bonuses keyed to slot level; Bloodied as a targeting test | Feat; Sear Undead; level 3 spells (Mass Healing Word, Revivify always prepared) |
| **Wizard (Evoker)** [SRD pp.77–82] | Spellcasting (3 cantrips, 4 → 6 prepared from the spellbook); spellbook (6 spells, +2 per level); Ritual Adept; Arcane Recovery; Scholar (Expertise in one knowledge skill); Evocation Savant; Potent Cantrip | Spellbook distinct from prepared list; rituals (+10 minutes, no slot, from the book without preparing); copying spells (2 hours and 50 GP per level); Short Rest recovery limited to once per Long Rest; half damage on a miss or a successful save; school tags on spells | Feat; Memorize Spell; level 3 spells |

Second wave, in rough order of cost [Judgement]: Barbarian, Ranger, Paladin, then Bard, Sorcerer, Monk, Warlock, Druid.

### RB-Q7-ORIGIN — Species, backgrounds, feats

| Pick | Traits | Rules it requires |
| --- | --- | --- |
| **Human** [SRD p.86] | Heroic Inspiration after each Long Rest; one extra skill; one Origin feat | Heroic Inspiration; Small-or-Medium choice |
| **Dwarf** [SRD p.84] | Darkvision 120 ft; Poison resistance and Advantage on saves against Poisoned; +1 HP per level; Stonecunning (Bonus Action Tremorsense 60 ft for 10 minutes, on stone) | Tremorsense; a "stone surface" map tag |
| **Elf** [SRD pp.84–85] | Darkvision 60 ft; lineage (Drow, High Elf, Wood Elf); Fey Ancestry; one of Insight, Perception or Survival; Trance (4-hour Long Rest; magic can't put you to sleep) | Lineage spells: Dancing Lights, Prestidigitation, Druidcraft at level 1; Faerie Fire, Detect Magic, Longstrider at level 3; Darkness, Misty Step, Pass without Trace at level 5. Elves automatically succeed on saves against Sleep. |
| **Halfling** [SRD p.86] | Brave; Halfling Nimbleness; Luck (reroll a natural 1 on any D20 Test); Naturally Stealthy | Moving through a larger creature's space; Hide while obscured only by a larger creature |
| **Orc** [SRD p.86] | Adrenaline Rush (Bonus Action Dash plus Temporary HP); Darkvision 120 ft; Relentless Endurance | Temporary Hit Points; "drop to 1 instead of 0" before the death rules trigger |

Deferred species: Dragonborn (area breath replacing an attack, flight at level 5), Gnome, Goliath (six ancestry options, Large form), Tiefling.

**Backgrounds** [SRD p.83]: Acolyte, Criminal, Sage, Soldier. Each gives +2/+1 or +1/+1/+1 across three listed abilities, two skills, one tool and one Origin feat. Ability increases come from background, not species.

**Origin feats** [SRD p.87]: Alert (add Proficiency Bonus to Initiative; swap Initiative with a willing ally), Magic Initiate (two cantrips and one level 1 spell, free once per Long Rest), Savage Attacker (once per turn roll weapon damage dice twice), Skilled.

**Fighting Style feats** [SRD pp.87–88]: Archery, Defense, Great Weapon Fighting, Two-Weapon Fighting.

**Level 4 feats** (extension): Ability Score Improvement, Grappler. These are the only two General feats in the SRD.

Content limit to label: Magic Initiate may choose the Cleric, Druid or Wizard list. Offer only Cleric and Wizard until Druid spells exist, and restrict every "choose any spell from list X" option to the implemented subset.

### RB-Q7-GEAR — Weapons, mastery, armor, items

**Weapons** [SRD pp.89–91]: implement the whole table except Lance, Musket and Pistol (35 weapons). The table is data; the cost is in the properties.

- Properties required: Ammunition (one piece per attack; recover half after a fight), Finesse, Heavy (Disadvantage unless Strength 13, or Dexterity 13 for ranged), Light, Loading, Range, Reach, Thrown, Two-Handed, Versatile.
- The Bandit Captain's Pistol can exist only as that stat block's attack line until firearms are wanted.

**Mastery properties** [SRD p.90], all eight, because a Fighter may choose any weapon:

| Mastery | Effect | Weapons in the set | Hidden difficulty |
| --- | --- | --- | --- |
| Cleave | After a hit, one extra attack on a second creature within 5 ft of the first and in reach; no ability modifier to damage; once per turn | Greataxe, Halberd | A new attack roll outside the normal attack count |
| Graze | On a miss, deal damage equal to the ability modifier | Greatsword, Glaive | Damage on a miss; can break Concentration and cause death-save failures |
| Nick | The Light property's extra attack moves into the Attack action; once per turn | Dagger, Light Hammer, Sickle, Scimitar | Does not grant an additional attack; see pitfalls |
| Push | On a hit, push up to 10 ft straight away if Large or smaller; no save | Greatclub, Pike, Warhammer, Heavy Crossbow | Forced movement into hazards and off ledges; does not provoke Opportunity Attacks |
| Sap | On a hit, target has Disadvantage on its next attack roll before your next turn | Mace, Spear, Flail, Longsword, Morningstar, War Pick | A one-shot debuff tied to a turn boundary |
| Slow | On a hit that deals damage, −10 ft Speed until your next turn; does not stack | Club, Javelin, Light Crossbow, Sling, Whip, Longbow | Requires damage actually dealt |
| Topple | On a hit, Constitution save (DC 8 + attack ability modifier + PB) or Prone | Quarterstaff, Battleaxe, Maul, Trident | A save on every hit; Prone then affects later attacks in the same turn |
| Vex | On a hit that deals damage, Advantage on your next attack against that creature before the end of your next turn | Handaxe, Dart, Shortbow, Rapier, Shortsword, Blowgun, Hand Crossbow | Feeds Sneak Attack; per-target state |

**Armor** [SRD p.92]: all twelve suits and the Shield. Required rules: armor training (without it, Disadvantage on Strength and Dexterity D20 Tests and no spellcasting), Strength requirement (−10 ft Speed), Stealth Disadvantage, don and doff times, Shield takes a Utilize action, only one base AC calculation applies (Mage Armor against worn armor).

**Items**: Potion of Healing (Bonus Action to drink or administer, 2d4 + 2) [SRD p.99]; Healer's Kit (stabilize without a check) [SRD p.97]; Thieves' Tools (DC 15 lock or trap) [SRD p.94]; Torch (Bright Light 20 ft, Dim 20 ft more, 1 hour); Rope; Caltrops; Oil; Holy Water; Acid; Alchemist's Fire (causes the Burning hazard); Holy Symbol; Arcane Focus; Component Pouch; Spellbook; ammunition; the starting packs. Magic items for levels 1–3: Potions of Healing and cantrip or level 1 Spell Scrolls only. Identification without the Identify spell takes a Short Rest in contact with the item [SRD p.102].

### RB-Q7-SPELLS — 40 spells

Class lists are on SRD pp.38–39 (Cleric) and pp.79–80 (Wizard). **C** = Concentration, **R** = Ritual, **BA** = Bonus Action, **Re** = Reaction.

**Cantrips (13)**

| Spell | Who | Drags in |
| --- | --- | --- |
| Guidance (C) | Cleric | You choose a skill when casting; +1d4 to checks with that skill for up to 1 minute |
| Light | Cleric, Wizard; Cultist Fanatic, Priest Acolyte | Light radius on an object; ends if recast |
| Sacred Flame | Cleric | Dexterity save; ignores Half and Three-Quarters Cover |
| Spare the Dying | Cleric | Range 15 ft; sets Stable |
| Thaumaturgy | Cleric; Cultist Fanatic, Priest Acolyte | Free-form minor effects; Advantage on Intimidation while the voice booms |
| Fire Bolt | Wizard | Ranged spell attack; ignites unattended flammable objects |
| Ray of Frost | Wizard | Speed −10 ft |
| Shocking Grasp | Wizard | Melee spell attack; target cannot make Opportunity Attacks |
| Mage Hand | Wizard | Remote object interaction; Magic action to control |
| Minor Illusion | Wizard | Illusions; Study action to disbelieve against spell save DC |
| Prestidigitation | Wizard; High Elf | Free-form minor effects |
| Dancing Lights (C) | Drow | Movable lights |
| Druidcraft | Wood Elf | Free-form minor effects |

**Level 1 (19)**

| Spell | Who | Drags in |
| --- | --- | --- |
| Bless (C) | Cleric; Priest Acolyte | +1d4 to attacks and saves for up to 3 creatures; needs a Holy Symbol worth 5+ GP |
| Command | Cleric; Cultist Fanatic | Five fixed one-word commands resolved on the target's next turn |
| Cure Wounds | Cleric | 2d8 + modifier; touch |
| Guiding Bolt | Cleric | 4d6; Advantage on the next attack against the target |
| Healing Word (BA) | Cleric; Priest Acolyte | 2d4 + modifier; triggers the one-slot-per-turn rule |
| Sanctuary (BA) | Cleric; Priest Acolyte | Attackers save or retarget; ends when the warded creature attacks, casts or deals damage |
| Shield of Faith (BA, C) | Cleric | +2 AC |
| Detect Magic (C, R) | Cleric, Wizard; High Elf | Ritual casting; aura sensing blocked by materials |
| Burning Hands | Wizard | 15 ft Cone; ignites objects |
| Charm Person | Wizard | Charmed; target is Friendly and knows afterwards |
| Feather Fall (Re) | Wizard | Reaction to a fall; needs the falling rule |
| Grease | Wizard | Difficult Terrain; Prone on failed saves on entry and at end of turn |
| Mage Armor | Wizard | Alternative base AC, 13 + Dexterity modifier |
| Magic Missile | Wizard | Auto-hit darts; the Shield interaction |
| Shield (Re) | Wizard | Reaction after being hit; +5 AC including against the triggering attack, until your next turn |
| Sleep (C) | Wizard | Wisdom save, Incapacitated, then Unconscious on a second failure. Nothing like the 2014 spell. |
| Thunderwave | Wizard | 15 ft Cube from self; push 10 ft; audible 300 ft |
| Faerie Fire (C) | Drow (level 3) | Lineage spell; read its text when implementing |
| Longstrider | Wood Elf (level 3) | Lineage spell; read its text when implementing |

**Level 2 (8)**

| Spell | Who | Drags in |
| --- | --- | --- |
| Aid | Cleric (always prepared) | Raises Hit Point maximum and current HP by 5 for 8 hours |
| Lesser Restoration (BA) | Cleric (always prepared) | Ends Blinded, Deafened, Paralyzed or Poisoned |
| Hold Person (C) | Cleric, Wizard; Cultist Fanatic | Paralyzed; repeat save each turn; Humanoids only |
| Spiritual Weapon (BA, C) | Cleric; Cultist Fanatic | Concentration; Bonus Action attack each turn |
| Invisibility (C) | Wizard | Invisible condition; ends on attack roll, damage or casting |
| Misty Step (BA) | Wizard | Teleportation; no Opportunity Attacks |
| Scorching Ray | Wizard | Three separate spell attacks |
| Shatter | Wizard | 10 ft Sphere; damages unattended objects |

**Extension to level 5 (+8):** Fireball, Counterspell (the target makes a Constitution save; a countered slot is not expended), Dispel Magic, Spirit Guardians, Mass Healing Word, Revivify (300 GP diamond consumed), Darkness and Pass without Trace (elf lineages).

Deliberately left out of the first set [Judgement]: Find Familiar (a second controllable creature), Silent Image and Suggestion (open-ended; good for this game later, hard to bound now), Web (Restrained, terrain, anchoring), Identify (the Short Rest method covers it), Flaming Sphere (movable hazard, and the errata issue in Q6), True Strike.

### RB-Q7-MONSTERS — 39 stat blocks, CR 0–3

All names are the SRD 5.2.1 names; several were renamed from 2014 (Q9). Stat blocks run alphabetically from SRD p.258; animals from p.344.

| CR | Monster | Type | Notable rule it needs |
| --- | --- | --- | --- |
| 0 | Commoner | Humanoid | Villager baseline |
| 0 | Rat | Beast | Does not provoke Opportunity Attacks |
| 1/8 | Bandit | Humanoid | — |
| 1/8 | Cultist | Humanoid | Extra fixed damage of a second type |
| 1/8 | Guard | Humanoid | Melee-or-thrown attack |
| 1/8 | Goblin Minion | Fey (Goblinoid) | Nimble Escape: Disengage or Hide as a Bonus Action |
| 1/8 | Giant Rat | Beast | Pack Tactics |
| 1/8 | Stirge | Monstrosity | Attach; automatic damage each turn; action to detach |
| 1/4 | Goblin Warrior | Fey (Goblinoid) | Extra damage if the attack roll had Advantage |
| 1/4 | Priest Acolyte | Humanoid | Casts Bless, Healing Word or Sanctuary once per day |
| 1/4 | Skeleton | Undead | Vulnerability to Bludgeoning |
| 1/4 | Zombie | Undead | Undead Fortitude: save to stay at 1 HP unless Radiant or a crit |
| 1/4 | Wolf | Beast | Pack Tactics; hit knocks Prone with **no save** |
| 1/4 | Boar | Beast | Charge needs 20 ft straight-line movement; Bloodied trigger |
| 1/4 | Swarm of Rats | Swarm | Shares spaces; resistances; weaker when Bloodied |
| 1/2 | Hobgoblin Warrior | Fey (Goblinoid) | Pack Tactics; poison rider |
| 1/2 | Scout | Humanoid | Multiattack |
| 1/2 | Tough | Humanoid | Pack Tactics |
| 1/2 | Shadow | Undead | Strength score drain; death at 0 Strength; Hide in dim light as a Bonus Action |
| 1/2 | Worg | Fey | Hit grants Advantage on the next attack against the target |
| 1/2 | Black Bear | Beast | Climb and Swim Speeds |
| 1 | Bugbear Warrior | Fey (Goblinoid) | 10 ft reach; hit grapples with no save (escape DC 12); drags freely |
| 1 | Goblin Boss | Fey (Goblinoid) | Reaction: swap places with an ally, who becomes the target |
| 1 | Ghoul | Undead | Paralysis on a failed save; elves and Undead unaffected |
| 1 | Specter | Undead | Hit Point maximum reduction; moves through creatures and objects |
| 1 | Giant Spider | Beast | Web (Recharge 5–6): Restrained until the web is destroyed |
| 1 | Dire Wolf | Beast | Pack Tactics; Prone on hit |
| 1 | Animated Armor | Construct | Blindsight; many immunities |
| 1 | Spy | Humanoid | Cunning Action; poison rider |
| 2 | Bandit Captain | Humanoid | Parry reaction (+2 AC against one melee hit) |
| 2 | Cultist Fanatic | Humanoid | Command, Hold Person, Spiritual Weapon |
| 2 | Berserker | Humanoid | Advantage on attacks and saves while Bloodied |
| 2 | Ogre | Giant | Large; high single-hit damage |
| 2 | Ghast | Undead | Poisoning aura at start of turn; paralysis |
| 2 | Mimic | Monstrosity | Adhesive grapple; object disguise |
| 3 | Hobgoblin Captain | Fey (Goblinoid) | 10 ft aura giving allies Advantage |
| 3 | Warrior Veteran | Humanoid | Parry; two attacks |
| 3 | Owlbear | Monstrosity | Two heavy attacks |
| 3 | Wight | Undead | Life Drain lowers HP maximum; slain Humanoids rise as Zombies; sunlight |

Boss picks by theme: Bandit Captain (bandits), Cultist Fanatic (cult), Goblin Boss then Hobgoblin Captain (goblinoids), Wight (undead), Owlbear or Ogre (wilderness). Encounter budgets come from the SRD's XP Budget per Character table: level 1 is 50/75/100 XP per character for low, moderate and high difficulty; level 3 is 150/225/400 [SRD p.202].

Monster-side rules to implement once: the stat-block notation (attack lines, "Saving Throw:" effect lines, Recharge, "N/Day"), monsters dying at 0 HP unless the GM decides otherwise [SRD p.17], one Initiative roll per group of identical creatures [SRD p.13], and the option to use static damage instead of rolling [SRD p.189].

### RB-Q7-CORE — Conditions, actions, exploration and social rules

**Conditions:** all 15 [SRD p.179]. Each is short, the monsters above use most of them, and they nest (Paralyzed, Stunned, Petrified and Unconscious include Incapacitated; Unconscious includes Prone).

**Actions:** all 12 [SRD pp.9–10, 176]: Attack, Dash, Disengage, Dodge, Help, Hide, Influence, Magic, Ready, Search, Study, Utilize. Plus Bonus Actions, Reactions, Opportunity Attacks, Unarmed Strike with its Damage, Grapple and Shove options, and improvised actions.

**Core resolution:** D20 Tests; Advantage and Disadvantage (any mix cancels completely) [SRD p.8]; Proficiency Bonus and Expertise; tool plus skill gives Advantage [SRD p.9]; Heroic Inspiration (reroll any die; one at a time) [SRD p.8]; Passive Perception [SRD p.186]; the DC ladder 5 to 30 [SRD p.6].

**Exploration:** Bright Light, Dim Light, Darkness; Lightly and Heavily Obscured; Darkvision, Blindsight, Tremorsense [SRD p.11]; one free object interaction per turn [SRD p.12]; breaking objects [SRD pp.177–178]; climbing, swimming, crawling, jumping; falling; Difficult Terrain; travel pace [SRD p.12]; Short and Long Rests; the traps and poisons the adventure actually uses [SRD pp.197–201].

**Social:** attitudes (Friendly, Indifferent, Hostile); the Influence action with its willing, hesitant, unwilling test and DC of 15 or the creature's Intelligence score if higher [SRD p.184]; Search with Insight to read a creature [SRD p.187]; Charmed.

**Combat:** Initiative and surprise; movement and size; cover; ranged attacks in melee; unseen attackers; critical hits; Resistance, Vulnerability, Immunity and their order; Temporary Hit Points; knocking out; death saves; Bloodied.

Deferred: mounted combat (needs a controllable second creature), underwater combat, sources of Exhaustion (implement the condition itself now), multiclassing, attunement beyond a counter, crafting.

### Apparently simple, actually hard

Ordered by expected engineering cost [Judgement].

1. **Reaction windows.** Shield triggers "when you are hit by an attack roll" and applies to that attack [SRD p.161]. Parry, Uncanny Dodge, Feather Fall, Opportunity Attacks, Counterspell and the Goblin Boss's Redirect Attack each interrupt at a different point: on the roll being made, on the hit, before damage, on leaving reach. The engine needs explicit interrupt points in attack and movement resolution, and a policy for what the player is shown before choosing. The rules do not say whether the attack total is revealed.
2. **Hide and the Invisible condition.** Hiding needs a DC 15 Stealth check, Heavy obscurement or at least Three-Quarters Cover, and no enemy line of sight. Success gives the Invisible condition "while hidden", and the check total becomes the DC to find you [SRD p.183]. The text does not say what happens when a hidden creature walks into plain view; "an enemy finds you" is the only hook. The project needs a written policy. Proposed [Judgement]: entering an enemy's unobstructed line of sight in Bright or Dim Light ends hiding at once unless that enemy is distracted; otherwise compare the stored Stealth total with Passive Perception whenever an enemy gains a new chance to notice.
3. **Light property and Nick.** Light gives one extra attack as a Bonus Action with a *different* Light weapon, without the ability modifier to damage unless negative. Nick moves that attack into the Attack action; it does not add a second one [SRD pp.89–90]. Combined with "equip or unequip one weapon when you make an attack" [SRD p.177] this produces weapon-juggling sequences. Define what "attack with a different weapon" requires in hand state.
4. **Opportunity Attacks.** Triggered when a creature you can see leaves your reach using its action, Bonus Action, Reaction or one of its speeds. Not by teleporting, and not by being moved without using those [SRD pp.15, 185]. The attack happens before the creature leaves. It may be an Unarmed Strike, so a grapple or shove is legal [Official: Sage Advice]. Reach weapons change the boundary.
5. **Grapple and Shove.** Options of Unarmed Strike. The target makes a Strength or Dexterity **save** (its choice) against 8 + Strength modifier + PB. Escaping costs an action and is a **check** against the same number [SRD pp.182, 190]. Size limit of one category; a free hand; one grapple per hand; dragging costs extra movement; the condition ends if the grappler is Incapacitated or the pair is separated beyond the grapple's range. Several monsters grapple on a hit with no save.
6. **Concentration.** One effect at a time; starting a second ends the first immediately; a Constitution save when you take damage, DC 10 or half the damage, capped at 30; ends on Incapacitated or death [SRD p.179]. Readied spells and casting times of a minute or more also use Concentration [SRD pp.105, 187]. Damage absorbed by Temporary Hit Points still counts [Official: Sage Advice].
7. **One spell slot per turn.** "On a turn, you can expend only one spell slot to cast a spell" [SRD p.105]. This includes Reactions on your own turn [Official: Sage Advice] and does not count slot-free casting (cantrips, Magic Initiate's free use, species spells, items, rituals).
8. **Surprise.** Only Disadvantage on Initiative [SRD p.13]. Invisible gives Advantage on Initiative [SRD p.184], so a hidden ambusher benefits on both sides. Nobody loses a turn.
9. **Death and dying.** Three successes or failures; natural 1 is two failures; natural 20 restores 1 HP; any damage at 0 HP is one failure, a crit is two, and hits from within 5 ft on an Unconscious creature are crits; damage equal to the HP maximum kills outright; Stable creatures regain 1 HP after 1d4 hours [SRD pp.17–18, 191]. Monsters die at 0 HP. Relentless Endurance and Undead Fortitude both intercept this.
10. **Rests.** A Short Rest interrupted by Initiative, damage or a non-cantrip spell "confers no benefits" [SRD p.187]. A Long Rest needs 1 HP to start, restores all HP and all Hit Dice, removes one Exhaustion level, can be resumed at +1 hour per interruption, and cannot be started within 16 hours of the last one [SRD p.185].
11. **Sleep, Hold Person, Turn Undead, Charm Person.** Conditions that end on damage, on a repeated save, on a third party's action or on the caster's state. Each has different end triggers; model the triggers generally.
12. **Hit Point maximum changes.** Aid raises it; Specter and Wight lower it; a maximum of 0 kills [SRD p.17]; a Long Rest restores it.
13. **Forced movement and Prone.** Push, Thunderwave, Topple, Wolf bites and Grease move or drop creatures without using their movement. Standing costs half Speed and is impossible at Speed 0 [SRD p.186], which is what makes Grappled plus Prone strong.
14. **Cover from creatures.** Another creature can give Half Cover [SRD p.15]. On a grid this needs a line-tracing rule the SRD does not supply.
15. **Bloodied.** No effect by itself [SRD p.16], but Preserve Life, Boar, Berserker and Swarm of Rats test it. It is also a natural thing to show the player.
16. **Free-form spells.** Thaumaturgy, Prestidigitation, Druidcraft, Minor Illusion and Command are small in text and unbounded in use. They are where the DM model will be asked to rule most often.

### Sources

SRD 5.2.1 pages as cited throughout. [Sage Advice Compendium](https://www.dndbeyond.com/sources/dnd/sae/sage-advice-compendium) for the items marked. Selection and ordering are [Judgement].

### Implementation consequences

- Build the reaction/interrupt model and the hands/equipment state before any class. Four of the top five hard items depend on them.
- Treat "who can choose what" as data with an `implemented` flag, so partial lists (Magic Initiate, High Elf cantrip swap, Evocation Savant) degrade visibly instead of silently.
- Stat blocks need a small effect language: on-hit condition with or without a save, rider damage by type, Recharge, per-day uses, aura at start of turn, Bloodied triggers.
- None of this replaces `experimental-situation-v1` until the knowledge gates are met. This section is a scope proposal for the K-gate packet.

---

## Q8 — Bookkeeping to automate, and simplifications that change the experience

**ID:** RB-Q8 · **Status:** research-proposed · **Confidence:** medium (mostly design judgement grounded in SRD text)

### Recommended answer

Automate every counter and timer exactly. A computer makes faithful bookkeeping free, and hidden shortcuts are what make an adaptation feel wrong. Offer simplifications only where the SRD itself makes the rule optional, and label any other departure in the UI and in the ruling log.

### Automate faithfully

| Bookkeeping | SRD basis |
| --- | --- |
| Hit Points, Temporary Hit Points (do not stack, are not healing), HP maximum changes | pp.16–18 |
| Spell slots, prepared lists, always-prepared spells, spellbook contents, ritual time (+10 minutes) | pp.104–106 |
| Concentration: which effect, save DC per damage taken, automatic end | p.179 |
| Condition durations and their end triggers: start or end of whose turn, repeat saves, "until damaged" | pp.176–191 |
| Per-turn budget: action, Bonus Action, Reaction, movement spent by mode, free object interaction, weapon equip or unequip with each attack | pp.10, 12–14, 177 |
| "Once per turn" trackers: Sneak Attack, Savage Attacker, Cleave, Nick, one spell slot | pp.61, 87, 90, 105 |
| Feature uses and recovery: Second Wind, Action Surge, Channel Divinity, Arcane Recovery, species traits, Magic Initiate | class and species pages |
| Death saves, Stable, the 1d4-hour recovery | pp.17–18 |
| Short and Long Rest eligibility, interruption, the 16-hour gap, Hit Dice | pp.185, 187 |
| Exhaustion level and its −2 per level to D20 Tests and −5 ft per level to Speed | p.181 |
| Heroic Inspiration: one at a time; Humans regain it on a Long Rest | pp.8, 86 |
| Ammunition, including recovering half after a fight | p.89 |
| Light sources and their burn time; in-world time generally | p.11; Torch |
| Costly and consumed Material components (Revivify's diamond; a Holy Symbol for Bless) | p.105 |
| Damage arithmetic order: other adjustments, then Resistance, then Vulnerability; round down | pp.5, 17 |
| XP and level thresholds (300, 900, 2,700, 6,500) | p.23 |

### Choices the SRD itself leaves open (safe to pick; still say which)

- **Carrying capacity.** "You can usually carry your gear and treasure without worrying about the weight" unless the GM requires the rule [SRD p.12]. Default it off, with a visible setting.
- **Fixed or rolled Hit Points per level** [SRD p.23], and **static or rolled monster damage** [SRD p.189].
- **Initiative scores** instead of rolls [SRD p.184], and **one roll per group** of identical monsters [SRD p.13].
- **Grid play.** The grid rules are a sidebar; entering any adjacent square, diagonals included, costs one square [SRD p.13].
- **Monsters dying at 0 HP** or being treated like characters [SRD p.17].
- **Travel**: summarise or use pace rules [SRD p.12].

### Simplifications that would change the experience (label them if adopted)

| Simplification | What it changes |
| --- | --- |
| Resting anywhere, at any time, without interruption risk | Removes resource pressure entirely. The largest single balance change available. |
| Resolving reactions automatically (always Shield, always Opportunity Attack) | Removes real decisions and spends resources the player wanted to keep. Prefer per-reaction "ask, always, never" settings. |
| Ignoring free hands and components | Makes weapon-and-shield casters stronger than written. With no War Caster feat in the SRD, strict tracking is harsh on Clerics. Proposed middle: track hands, let the equip and unequip rules do their work, and show why a cast is blocked. |
| Unlimited ammunition, light and rations | Removes exploration pressure; makes Darkvision and the Light cantrip less valuable. |
| Showing enemy AC, HP and roll totals | Turns Shield, Parry and target choice into arithmetic. Bloodied is a reasonable public signal. |
| Reloading saves after bad rolls | Removes death and failure stakes. The project's checkpoint design already has to take a position on this. |
| Passive Perception only, or active Search only | Changes how hidden things are found. The SRD uses both: passive when not consciously searching [SRD p.186], and a check that only works when the search is near the object [SRD p.12]. |
| Free talking in combat | The SRD allows brief utterances for free and requires an action for an attempt to persuade a foe [SRD p.13]. Unlimited parley each turn is a different game. This interacts directly with the composer-always-available principle; it needs an explicit design decision. |
| Simplified vision (no Dim Light) | Removes Disadvantage on sight-based Perception and weakens the Hide rules. |
| Rounding distances to rooms or zones | Breaks reach, Opportunity Attacks, auras and area spells. |

### Implementation consequences

- Every variant is a named setting stored with the campaign, shown in the ruling log, and fixed for that campaign's rules version.
- The ruling log should be able to answer "why could I not do that?" from the tracked state (no Bonus Action left, a slot already spent this turn, no free hand).
- The talking-in-combat question should go to the owner as a decision, not be settled by default.

---

## Q9 — Common mistakes to check in a videogame adaptation (2014 versus 2024)

**ID:** RB-Q9 · **Status:** research-proposed · **Confidence:** high for each right-hand statement (checked against the SRD); medium for the left-hand descriptions of the 2014 rule, which rely on the conversion guide where it speaks and on memory otherwise

Use this as a review checklist and as trigger terms for an evaluation that detects 2014 answers. The left column is the mistake; it is either the 2014 rule, a common house rule, or a videogame convention.

### Combat flow

| # | Mistake | SRD 5.2.1 |
| --- | --- | --- |
| 1 | Surprised creatures skip their first turn; a "surprise round" | Surprise is Disadvantage on Initiative only [p.13] |
| 2 | Grapple and shove are contested Athletics checks | Unarmed Strike options; the target makes a Strength or Dexterity save against 8 + Str mod + PB; escaping is an action and a check [pp.182, 190] |
| 3 | Grappled only sets Speed to 0 | Also Disadvantage on attacks against anyone but the grappler [p.182] |
| 4 | Stunned creatures cannot move | Stunned does not set Speed to 0 [p.189; conversion guide; Sage Advice] |
| 5 | Incapacitated has no effect on Initiative or speech | Disadvantage on Initiative; cannot speak; Concentration ends [p.184] |
| 6 | Opportunity Attacks only against hostile creatures; teleporting or being shoved provokes | "A creature that you can see"; never on teleport or on movement that doesn't use the creature's own action, Bonus Action, Reaction or speeds [pp.15, 185] |
| 7 | An ally's space is Difficult Terrain | Not for allies or Tiny creatures; ending a turn in another's space makes you Prone [p.14] |
| 8 | Drawing a weapon uses the single free object interaction | Equip or unequip one weapon with each attack of the Attack action [p.177] |
| 9 | Two-weapon fighting is a general combat rule; the off-hand attack always costs the Bonus Action | It is the Light weapon property; Nick moves the extra attack into the Attack action [pp.89–90] |
| 10 | Weapons are only damage dice | Mastery properties, for characters with the Weapon Mastery feature [p.90] |
| 11 | Knocking out leaves the target at 0 HP | 1 HP, Unconscious, starts a Short Rest [p.17] |
| 12 | Roll one damage result for every multi-target effect | Only for effects that force saves at the same time [p.16] |
| 13 | Natural 20 or 1 decides ability checks and saves | Only attack rolls [p.7]. Death saves have their own 1 and 20 rules. |
| 14 | Helping an ability check needs nothing | You must have proficiency in the skill or tool you help with [pp.182–183] |
| 15 | Flanking gives Advantage | No flanking rule exists in the SRD |
| 16 | Shove or jump as a Bonus Action; throwing potions to heal | Videogame conventions, not rules |

### Stealth and senses

| # | Mistake | SRD 5.2.1 |
| --- | --- | --- |
| 17 | Hiding is Stealth contested by Passive Perception, with no minimum | DC 15 check, cover or obscurement requirement, grants Invisible while hidden, and the total becomes the DC to find you [p.183] |
| 18 | Invisible means unseeable and magical | It is a condition with three effects, also granted by hiding; it gives Advantage on Initiative [p.184] |
| 19 | Search covers Investigation | Search is Wisdom (Insight, Medicine, Perception, Survival); Study is Intelligence (Arcana, History, Investigation, Nature, Religion) [pp.187, 189] |

### Magic

| # | Mistake | SRD 5.2.1 |
| --- | --- | --- |
| 20 | "If you cast a Bonus Action spell, the only other spell this turn is a one-action cantrip" | One spell slot per turn; slot-free casting is unrestricted [p.105] |
| 21 | "Cast a Spell" and "Use an Object" actions | Magic and Utilize [pp.185, 191] |
| 22 | Action Surge allows a second spell | The extra action cannot be the Magic action [p.48] |
| 23 | Only some classes cast rituals | Anyone with a Ritual spell prepared; Wizards from the book [pp.78, 104] |
| 24 | Sleep uses a Hit Point pool; no save | Wisdom save, Concentration, Incapacitated then Unconscious [p.163] |
| 25 | Cure Wounds 1d8, Healing Word 1d4 | 2d8 and 2d4 [pp.121, 139] |
| 26 | Spiritual Weapon needs no Concentration | It does [p.165] |
| 27 | Guidance adds 1d4 to one check of any kind | Choose a skill; applies to checks with that skill for the duration [p.138] |
| 28 | Counterspell is an ability check by the counterspeller and burns the target's slot | The target makes a Constitution save; a countered slot is not expended [p.120] |
| 29 | True Strike gives Advantage next turn | It is an attack with a weapon, using the spellcasting ability [p.171] |
| 30 | Divine Smite is a feature that spends a slot after a hit | It is a spell in the SRD [p.125], so the one-slot-per-turn rule applies (relevant when Paladin is added) |
| 31 | Lesser Restoration takes an action | Bonus Action [spell text] |
| 32 | Concentration save DC has no cap | Capped at 30 [p.179] |

### Characters

| # | Mistake | SRD 5.2.1 |
| --- | --- | --- |
| 33 | "Race" gives ability score increases | Species gives none; background gives them and an Origin feat [p.83] |
| 34 | Clerics choose a subclass at level 1, Wizards at level 2 | Level 3 [pp.37, 78] |
| 35 | Feats are an optional rule | Backgrounds grant an Origin feat; level 4 offers a feat, of which Ability Score Improvement is one [pp.83, 87] |
| 36 | Inspiration grants Advantage | Heroic Inspiration rerolls a die after rolling it [p.8] |
| 37 | Sneak Attack needs "an enemy of the target" adjacent | "At least one of your allies" within 5 ft who is not Incapacitated [p.62] |
| 38 | Second Wind is one use per Short Rest; Channel Divinity fully recharges on a Short Rest | Each has 2 uses at these levels and regains 1 per Short Rest [pp.37, 48] |
| 39 | Half-Elf and Half-Orc are options | Not in SRD 5.2.1; Orc and Goliath are [SRD landing page] |
| 40 | Tool proficiency and skill proficiency do not combine | Both applying gives Advantage [p.9] |
| 41 | "Armor proficiency" | Armor training; without it, no spellcasting [p.177] |

### Rest, death, items

| # | Mistake | SRD 5.2.1 |
| --- | --- | --- |
| 42 | A Long Rest restores half your Hit Dice | All of them [p.185] |
| 43 | Only an hour of strenuous activity breaks a Long Rest | Rolling Initiative, taking damage, a non-cantrip spell, or an hour of exertion; resumable at +1 hour each; a Short Rest's benefit if at least an hour passed [p.185] |
| 44 | Exhaustion is a six-row table of different penalties | −2 per level to all D20 Tests, −5 ft Speed per level, death at 6 [p.181] |
| 45 | Drinking a potion takes an action | Potion of Healing is a Bonus Action to drink or administer [p.99] |

### Monsters

| # | Mistake | SRD 5.2.1 |
| --- | --- | --- |
| 46 | Using 2014 names | Goblin Warrior, Bugbear Warrior, Hobgoblin Warrior, Cultist Fanatic, Tough (was Thug), Priest Acolyte, Warrior Veteran; Orc and Drow stat blocks are omitted with listed substitutes [conversion guide] |
| 47 | Assuming goblinoids are Humanoids | Goblin, Hobgoblin and Bugbear stat blocks are Fey (Goblinoid) [stat blocks]. Hold Person and Charm Person do not affect them. |
| 48 | Adding a save to every on-hit rider | Several attacks apply Prone or Grappled on a hit with no save (Wolf, Dire Wolf, Bugbear Warrior, Mimic) |
| 49 | "Innate Spellcasting"; computing Initiative from Dexterity alone | Spellcasting is an action entry with at-will and per-day uses; stat blocks print an Initiative modifier and score [conversion guide] |
| 50 | Ignoring Bloodied | Defined at half Hit Points or fewer; several stat blocks and Preserve Life key off it [pp.16, 177] |

### Adaptation mistakes that are not about editions

- Sneak Attack limited to once per *round*. It is once per *turn*, so an Opportunity Attack can carry it [Official: Sage Advice].
- Dodge protecting against attackers you cannot see. The glossary requires that you can see the attacker [p.181].
- Letting a model narrate a hit before the engine resolves the reaction window.
- Treating the Influence action as mind control. An unwilling creature simply does not comply, with no roll [p.184].
- Letting Heroic Inspiration reroll only d20s. It rerolls "any die" [p.8].
- Letting two Advantages beat one Disadvantage. Any mix cancels to a straight roll [p.8].
- Rounding up. The general rule is to round down [p.5].
- Forgetting that a fall leaves the creature Prone unless it took no damage [p.182].

### Sources

- SRD 5.2.1 pages as cited.
- [Converting to SRD 5.2.1](../../manuals/converting-to-srd-5.2.1.pdf): tags every item as New Name, New Rule or Revised Rule. [Official]
- [Sage Advice Compendium](https://www.dndbeyond.com/sources/dnd/sae/sage-advice-compendium): Stunned movement; Sneak Attack once per turn on any turn; Unarmed Strike options on Opportunity Attacks; one slot per turn including Reactions. [Official]
- [Updates in the Player's Handbook (2024)](https://www.dndbeyond.com/posts/1810-updates-in-the-players-handbook-2024): official list of revised rules and renamed terms. [Official]

### Implementation consequences

- Turn each row into at least one regression case. Rows 1, 2, 9, 17, 20, 24, 42 and 44 are the ones a 2014-trained model is most likely to get wrong confidently [Judgement].
- Add the left-column terms ("surprise round", "Cast a Spell action", "contested Athletics", "Thug", "half your Hit Dice") to a lint that flags DM output and retrieved evidence.
- Keep the SRD 5.2.1 names as canonical identifiers in the vocabulary proposal, with 2014 names as rejected aliases that map to a "wrong edition" response.

---

## Section C — real rules questions

Thirty community-sourced questions in the interview's template are in [`evals/rules-questions-research.json`](../../evals/rules-questions-research.json), split 20 development and 10 held-out, with the split fixed in the file. They stand in for the expert's questions until real ones arrive. They are **not** the expert's. The held-out ten have been seen by the agent that wrote the expected answers, so they are held out from *tuning*, not blind in the strict sense the interview describes.

## If the expert answers later

1. Record their answers verbatim beside the matching `RB-Q*` ID; mark each research answer kept, amended or superseded.
2. Their own questions go in a separate file with their provenance. Keep this community file as a second, differently sourced set.
3. Re-split only the expert's set. Do not move items between the existing dev and held-out lists.
4. Anything here that an expert contradicts on a point of published rule should be re-checked against the PDF before either side is trusted.
