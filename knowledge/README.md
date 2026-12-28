# Rules knowledge for the Dungeon Master

Everything the DM model is told about the rules comes from this directory. It is read-only at run time, loaded once by
`Dm.Core.Knowledge.RuleLibrary`, and no model is called to retrieve from it.

**Status.** The source is the pinned SRD 5.2.1 (`manuals/SRD_CC_v5.2.1.pdf`, CC-BY-4.0; see
[srd/ATTRIBUTION.md](srd/ATTRIBUTION.md)). Every rule card is `status: draft`: its anchors are verified verbatim
against the PDF text, but no expert has reviewed the summaries. This is not an approved rulepack, and it is separate
from campaign memory and from the DM-craft policy in `dm/policy/`.

## Layout

```
knowledge/
  srd/
    srd-5.2.1.raw.txt, srd-5.2.1.layout.txt   earlier plain-text extractions (not used by the code; do not edit)
    sections/*.md        1804 sections, one per heading, with frontmatter (id, heading path, PDF pages, source hash)
    index.json           section ids, titles, pages, parent/children
    pages.json           plain text of each PDF page in reading order (used to verify anchors)
    ATTRIBUTION.md
  rules/
    cards/*.md           167 rule cards: the source of truth, one file per card
    intents.json         the closed list of intents and scene tags
    routing.json         intent -> cards, scene tag -> cards, miss fallback
    rulings/*.json       the override layer
    query-terms.es.json  Spanish query words -> English card terms
    build/cards.json     generated from cards/ (committed; the game loads this)
    build/report.md      generated build report
    eval/retrieval-gold.json, EVAL.md   retrieval evaluation
tools/knowledge/
  split_srd.py           PDF -> srd/sections, index.json, pages.json
  build_cards.py         cards/*.md -> build/cards.json, with all checks
```

Section ids are `srd521:sec.<chapter>.<heading>…`; card ids are `srd521:<kind>.<slug>` with kinds `core`, `action`,
`combat`, `move`, `cond`, `hazard`, `explore`, `social`, `magic`, `equip`, `dm`.

## A rule card

```markdown
---
id: srd521:move.climbing
title: "Climbing"
intents: [climb]                       # from intents.json
tags: [exploration]                    # scene tags from intents.json
requires: [srd521:core.skills-physical]   # cards sent along with this one when it is routed
aliases: [scale, wall, cliff, rope, ladder]   # extra search words
anchors:
  - section: srd521:sec.rules-glossary.rules-definitions.climbing
    page: 178
    quote: "While you’re climbing, each foot of movement costs 1 extra foot (2 extra feet in Difficult Terrain)."
    # the quote must appear verbatim on that page and in that section
provenance: srd-text
status: draft
---

## Rule                  what the SRD says, at most 120 words
## The DM decides        the judgement calls the rule leaves open
## The engine resolves   what the code computes; the DM must not redo it
## Common mistakes       habits from the 2014 rules or other games
```

Cards are written as plain statements for a model to read as reference, and are rendered for a prompt by
`RuleCard.ToPromptText()`, which always ends with the card id so a ruling can cite it.

## Change something (each is a one-file change, plus a rebuild for cards)

| To… | Edit | Then |
|---|---|---|
| Fix or reword a card | `rules/cards/<kind>.<slug>.md` | rebuild |
| Add a card | new file in `rules/cards/`; if it lists an intent or tag, add its id under that key in `routing.json` | rebuild |
| Override a rule for a campaign, or record an expert correction | add an entry to a file in `rules/rulings/` | nothing: rulings are read at load |
| Add guidance where the SRD is silent | a ruling with `"slot": "note"` (or `"new_card"`) | nothing |
| Teach search a Spanish word | `rules/query-terms.es.json` | nothing |
| Add an intent or scene tag | `rules/intents.json`, and route it in `routing.json` | rebuild |

Rebuild and check:

```sh
python3 tools/knowledge/build_cards.py           # validate everything, write build/cards.json and build/report.md
python3 tools/knowledge/build_cards.py --check   # validate only; also fails if build/cards.json is stale
python3 tools/knowledge/build_cards.py --find "each foot of movement costs 1 extra foot"   # where a quote lives
. tools/env.sh && dotnet test engine/Dm.sln --filter "FullyQualifiedName~Knowledge"
```

The build fails, with every problem listed, on: an unknown intent, tag or `requires` id; an anchor whose section does
not exist, whose page is outside the section, or whose quote is not found verbatim (after normalising quotes, dashes
and whitespace) on both the page and the section; a Rule over 120 words; a card intent that `routing.json` does not
route to that card; an intent with no routing entry; a malformed ruling. A unit test fails if `cards/` was edited
without rebuilding.

Re-splitting the SRD (only needed if the splitter changes; needs poppler's `pdftohtml`):

```sh
python3 tools/knowledge/split_srd.py    # deterministic: same PDF, same bytes out
```

Section ids are anchors for the cards, so re-run `build_cards.py` afterwards.

## The override layer

`rules/rulings/*.json` holds `{"rulings": [ … ]}`; each entry:

```json
{
  "id": "ruling:house-0001",
  "target": "srd521:move.climbing",
  "tier": "campaign_house",
  "slot": "rule",
  "text": "In this campaign climbing costs no extra movement.",
  "author": "campaign owner", "date": "2027-01-05",
  "replaces": "ruling:rp-0009"
}
```

- `tier`, highest precedence first: `campaign_house` > `expert` > `srd_text` > `research_provisional`. A card's own
  text ranks as `srd_text`.
- `slot`: `rule`, `dm_decides`, `engine_resolves`, `common_mistakes` replace that part of the card; `note` adds a line
  and never conflicts; `disable` removes the card; `new_card` creates one (`target` is the new id; add `title`).
- One winner per card and slot: higher tier, then later date. A `research_provisional` ruling cannot replace or disable
  SRD text; it can add notes and new cards. `replaces` retires an earlier ruling of the same or a lower tier.
- Nothing is dropped silently: `RuleLibrary.Rulings` lists every ruling as applied or lost, with the reason and what it
  lost to (`Rulings.ToReportText()`). A replaced card shows `Override: … replaced by ruling …` in its prompt text.
- A campaign's own house rulings can also be passed in code: `RuleLibrary.Load(dir, extraRulings)`.

`research-provisional.json` holds four notes. DM-craft guidance is in `dm/policy/dm-policy.research-v1.json` and is
not repeated here.

## Retrieval

```csharp
var library = RuleLibrary.Load("knowledge");
var selection = new RuleRetriever(library).Select(new RuleQuery {
    Intents = ["climb"], Text = "trepo por el muro mojado", SceneTags = ["heavy_precipitation"], TokenBudget = 1600 });
string prompt = selection.ToPromptText();
```

1. **Routing**: each intent's `always` cards, then each scene tag's cards (`routing.json`).
2. **Text**: BM25 over card text, plus a bonus for query words in a card's title, aliases or intents, plus a bonus when
   the query contains a card's title as a phrase. Cards listed under the intent's `also`, or tagged with a current
   scene tag, are boosted. Up to `MaxTextCards` (4) are added.
3. **Requires**: one level, for the routed cards (or for the best text match when nothing was routed).
4. Duplicates are removed; the list is trimmed from the end to the token budget and the trimmed cards are reported in
   `Dropped`. Every selected card carries its `Reason`.
5. **Miss**: when nothing matched, `Miss` is true, `MissMessage` is
   `no rule card matches; use a discretionary ability check per srd521:core.ability-checks`, and that card is returned.
   When only a weak text match was found, `WeakMatch` is true and the same card is appended.

`library.LookupSection(id)` returns the full text of an SRD section; `library.Search(text, k)` is BM25 over all 1804
sections, for spells, monsters, magic items, equipment and class features, which have no cards.

Retrieval quality and its limits are in [rules/EVAL.md](rules/EVAL.md).

## Known gaps

- Cards cover general play (core, actions, combat, movement, conditions, hazards, exploration, social, magic rules,
  equipment rules, DM-side encounter maths). Spells, monsters, magic items, feats, species and class features are
  sectioned and searchable but have no cards. Each class is one large section.
- "Common mistakes" lines that compare with the 2014 rules are builder knowledge. The anchors support the Rule, not
  those comparisons.
- Table extraction is imperfect: a few tables have merged header cells, the Armor table is in two pieces, stat-block
  ability tables are plain lines, and "1½" reads "11/2" in High Jump. Check a table against the PDF before relying on
  a cell.
- Where the SRD gives no number (pickpocketing DC, foraging yields, haggling), the cards say so and leave it to the DM.
- The Spanish term map is a few hundred words. An unmapped Spanish verb with no intent becomes a miss, not a wrong card.
