# Dungeon mAIster — repository instructions

A single-player 3D RPG: an LLM Dungeon Master improvises a different adventure for every party, on top of a
deterministic rules engine (D&D SRD 5.2.1) that owns dice, state and saves. Godot 4.8 .NET presents it.

Read [CONTEXT.md](CONTEXT.md) (where to go for a task) and [MEMORY.md](MEMORY.md) (current state, next steps) first.
[PLAN.md](PLAN.md) is the product specification; where it mentions pixel art, Unity, Phaser or a browser target it is
superseded by the owner decisions below.

## Owner decisions (2026-12-28)

- Engine: **Godot 4.8, 3D, desktop (macOS first)**. Our own headless C# engine underneath. No browser demo.
- DM model: **Claude through the logged-in `claude` CLI** (subscription), **local Ollama fallback**; minor NPCs may
  run on the local model. **Never use a paid API key**; ask the owner before any paid cost.
- **Tests and simulated games run on Opus or Sonnet, never Fable** (owner rule, 2027-01-01), whatever model the lead
  session uses. Every model call names its model (`dm/models.json`); subagents that test or play are given one of the two.
- **Memory first** (owner, 2027-01-01): the DM works like a Claude Code session with the whole game in reach: a register of who
  heard, saw and was promised what; one file per character for what they learn; characters answer only from what the DM gives
  them; leaks and knowledge are checked by a model, not by word matching. The engine makes what the DM says true.
- Free tools and **CC0 assets** are allowed; record every source and licence in `game/assets/ASSETS.md`.
- Commit to `main` in small verified steps and push to `origin`.
- The expert interview was never answered. Rules and DM-craft answers are **research-provisional**
  (`docs/expert-review/research-answers-*.md`, `dm/policy/`), built to be replaced if the expert answers.
- The lead agent may design, implement and accept changes without asking. Subagent teams are encouraged.

## The three pillars (judge every change against them)

1. Every party feels different: variety comes from engine-drawn oracle inputs and procedural maps, not model habit.
2. The story is improvised by the DM model; free text is the main interface. No dialogue menus.
3. It stays coherent: canon is committed events and facts; the model receives assembled context and returns
   proposals; the engine validates, rolls and commits.

## Non-negotiable

- Rules are deterministic and headless. Same state + same RNG stream ⇒ same result. No I/O or wall-clock in rules.
- The model never writes state, never rolls, never states a number the engine did not produce, and cannot soften a
  result after the roll: stakes and both outcomes are fixed before the dice.
- Player speech is not world truth; an offer is not a transfer; a question is not an action.
- Hidden facts are filtered before they reach a prompt or the client, never merely hidden in the UI.
- Art never defines collision, mechanics or random draws.
- SRD 5.2.1 text (`knowledge/srd/`, `manuals/`) is the rules authority. Every deliberate simplification is listed
  in `rulepack/srd-5.2.1/README.md`. Research-provisional content is labelled as such, never as expert-approved.
- Tests use temporary databases, never the player's saves under `var/`. Never `git clean` or reset destructively.

## Quiet and cool (owner rule, 2026-12-29)

- **Automated runs never make sound.** Always launch Godot as `"$GODOT"` after `. tools/env.sh` (a wrapper that forces
  the dummy audio driver). Never call the real binary, `afplay`, `say` or anything audible. Only the owner plays
  with sound, through `tools/play.sh`.
- **Do not cook the machine.** The wrapper runs one Godot at a time, capped at 30 fps; use `DM_BENCH=1` only for a
  short frame-time measurement. Do not run renders, builds and the local model in parallel across agents.

## Setup and verification

```sh
. tools/env.sh                    # dotnet 10 and $GODOT (user-local installs, see tools/README.md)
dotnet test engine/Dm.sln         # headless engine tests
dotnet build game/DmGame.csproj   # Godot C# project
"$GODOT" --path game              # run the game
```

Run the engine tests after engine changes. For visual changes, capture a screenshot with the game's screenshot
mode and look at it; say plainly when something was not visually checked. Live model tests are opt-in
(`DM_LIVE_LLM=1`) and use the owner's subscription, so keep them small.

## Keep the handoff current

Update MEMORY.md when a session changes decisions, state or next steps. Keep it short and current; history lives in
git and `docs/archive/`. No secrets or private prompts in the repository.
