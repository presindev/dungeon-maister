# Simulated players and coherence audits

Long sessions nobody has to type. A cheap model plays a **persona** against the real DM; afterwards the campaign is
audited. Both commands live in `engine/src/Dm.Cli/Sim.cs`; personas and scenarios are data in `personas.json`.

```sh
. tools/env.sh
DB=/some/scratch/dir/sim.sqlite          # never var/adventures.sqlite
dm new --bible docs/showcase/adventure-wow-001.json --seed wow-001 --id sim-a --db $DB --hero "free text"
dm simulate sim-a --persona negotiator --scenario long-a --turns 42 --reload-at 12 --db $DB --out session.md --stats run.json
dm audit sim-a --judge --db $DB --out audit.md
```

## `dm simulate`

- **Personas** (`personas`): negotiator, forgetful (asks again), liar (asserts false canon), murder_hobo, wanderer
  (off-plot), spanish. The player model (role `sim_player`, Haiku) sees only what a player would: the recent journal,
  the place, the ways out and who is here.
- **Scenarios** (`scenarios`): things that must happen at given turns so that a run covers what we audit: a `line`
  typed verbatim (a planted fact, and the question about it thirty turns later), a `hint` for the player model
  (travel, recruit, pick a fight, push for an ending), or a `command` (`/rest long`).
- The scenarios in the file: `long-a` and `long-b` (the two 40-turn sessions every pass re-runs: a planted fact and
  its recall, travel, a rest, a recruit, a fight), `rolls` (twelve attempts in a row, for the time from the player's
  line to the dice), `verify` (nine turns on a played campaign) and `finale` (a fresh campaign pressed for its central
  secret and then driven with `/wait day` until a clock fills and the DM closes the story), `truths` (a fresh campaign
  aimed at three secrets, then days of waiting) and `truths-end` (nine turns on a copy of a campaign that has played
  `truths` for 13).
- A `command` step can be any text-client command: `/rest long`, `/wait day`, `/wait 6` (hours), `/go <exit>`.
  The simulated player takes a level as soon as the sheet offers one (`/levelup`), and when the adventure ends the
  transcript closes with the ending summary (`/ending`: epilogue, fronts, what was left open).
- Stakes are accepted; fights are played by a plain policy (attack what can be attacked, otherwise close in).
- `--reload-at T` saves after turn T, opens the campaign again from the store and compares the context the DM would
  be given before and after, character by character.
- Each turn records the size of the changing context, the largest prompt in tokens, latency by path and rejections;
  the harness also flags party coins that change without a coin or item event.

## `dm audit`

Deterministic, from the event log, the turn log and the final state:

1. every proper noun the DM used resolves to a registered name;
2. nobody speaks after their death event;
3. what the validator rejected at play time (invented names, absent speakers, knowledge boundaries, outcome tellings
   replaced by the pre-roll consequence), counted;
4. no negative coins or stacks, no unique story item with two holders;
5. arrivals follow from the place left, and the party is where the state says;
6. promises past due were surfaced by a DM beat;
7. the same intent on the same skill never got two different DCs;
8. no sentence told twice, no opening that has become a habit.

The audit also prints **style numbers**, which are counts, not judgements: how many stakes used the "Succeed and… /
Fail and…" formula and their commonest openings, the time from the player's line to the roll (median, and how many
under 12 s) and to the stakes first being readable, how many lead-ins mostly told the player's own words back, the
DM's set-ups recorded, paid off and still open, and where every story object is.

`--judge` adds one model call (role `judge`) that reads the whole numbered transcript and the ruling ledger and lists
contradictions, dropped threads, repeated beats, boilerplate, railroading and DC inconsistency by line number, with
five 1–5 scores. The judge is a model: treat its findings as leads to check, not as measurements.

The simulated player is told its character's name, and the host account's name is scrubbed from its lines; even so,
read a transcript before copying it into the repository.

Results of the runs so far: `docs/research/dm-latency.md`, sections 5, 9 and 11. Transcripts: `docs/showcase/session-long-*.md`.
