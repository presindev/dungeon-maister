# Simulated players and coherence audits

Long sessions nobody has to type. A cheap model plays a **persona** against the real DM; afterwards the campaign is
audited. Both commands live in `engine/src/Dm.Cli/Sim.cs`; personas and scenarios are data in `personas.json`.

```sh
. tools/env.sh
DB=/some/scratch/dir/sim.sqlite          # never var/campaigns.sqlite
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

`--judge` adds one model call (role `judge`) that reads the whole numbered transcript and the ruling ledger and lists
contradictions, dropped threads, repeated beats, boilerplate, railroading and DC inconsistency by line number, with
five 1–5 scores. The judge is a model: treat its findings as leads to check, not as measurements.

Results of the runs so far: `docs/research/dm-latency.md`, section 6. Transcripts: `docs/showcase/session-long-*.md`.
