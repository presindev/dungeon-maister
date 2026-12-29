# Dungeon mAIster — current state

**Updated:** 2026-12-28. History before this date: `docs/archive/2026-09/` and git.

## Direction

Restarted on Godot 4.8 .NET (3D) with a new headless C# engine. Owner decisions are in [AGENTS.md](AGENTS.md).
The September Node/Canvas slice and the Unity migration are retired (in git history).

## State

- Toolchain is user-local (Homebrew needs admin here): .NET 10 in `~/.dotnet`, Godot 4.8 mono in `~/.local/godot`.
- Engine (`engine/Dm.sln`, 1502 tests green on 2026-12-28): Rules (SRD 5.2.1 levels 1-5, 40 spells, 55 monsters,
  tactical AI), World (six map families, catalog, pathfinding, sight, light), Story (oracle, names, bible, fact
  store, context assembly, drama manager, export), Llm (Claude CLI + Ollama router), Knowledge (167 rule cards,
  rulings override layer), Campaign store, AdventureForge.
- First real adventure forged end to end: `docs/showcase/adventure-wow-001.json` (about 10 min on Opus high).
- The game is playable in text: `GameSession` (one facade: deterministic commands + streamed DM turns, server-side
  visibility, autosave, checkpoints) and the Director turn loop (one `dm_turn` call per free-text turn, plan
  validated before anything is applied, stakes before dice, closed effect list). CLI: `dm new | play | script | list`.
  API guide and findings: [engine/src/Dm.Core/Director/README.md](engine/src/Dm.Core/Director/README.md).
  DM charter and task contracts are data in `dm/charter/`, `dm/tasks/`.
- Measured live (Sonnet, low effort, wow-001, about 90 calls): talk 12-22 s, a check 19-26 s, DM beats 4-11 s, first
  narration text about 9 s; repairs on 3 of the last 26 turns, no failed turn. Transcripts:
  `docs/showcase/session-{social,action,combat}.md`; reusable cases: `evals/session/`.
- Research-provisional answers to the expert interview: `docs/expert-review/research-answers-*.md`,
  `dm/policy/dm-policy.research-v1.json`. Decision: official errata go in `rulepack/srd-5.2.1/rules_patches.json`.
- Art direction: Quaternius megakits + ambientCG/Poly Haven PBR; 1 grid cell (5 ft) = 2 m. Raw downloads are
  local only (`game/assets/third_party`, 1 GB); used files are copied to `game/assets/kits`.
- The Godot game is wired end to end (`game/scripts/Game/`, see the Game section of `game/README.md`): title →
  ready-made "The Frozen Canal" or forge → world (click-to-move, verbs, exits, free text, stakes → d20 → outcome,
  speech bubbles, combat with ribbon/action bar/targeting, sheet, inventory, journal, map, camp, pause, checkpoints,
  ending). `tools/autoplay.sh <script> [scripted|live]` drives it silently on `var/dev/` databases;
  `DM_MODEL=scripted` is an offline stand-in DM. Gallery: `docs/gallery/game-*.png`.
- In progress: 3D level renderer; characters, animation, VFX.
- Not yet exercised live or in tests: `npc_minor` fast path, `dm_fast` combat flavour, hero from free text, long
  sessions (summaries, companions joining, endings).

## Next

Godot game shell on top of GameSession (menus, composer, narration, dice, combat HUD, journal), audio, then
long-play coherence evals and tuning. Shorten forge time (try lower effort). Turn latency is the main weakness:
try a shorter stable prefix, fewer pre-written branches, and a fast path for plain talk.
