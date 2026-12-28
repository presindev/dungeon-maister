# Dungeon mAIster — current state

**Updated:** 2026-12-28. History before this date: `docs/archive/2026-09/` and git.

## Direction

Restarted on Godot 4.8 .NET (3D) with a new headless C# engine. Owner decisions are in [AGENTS.md](AGENTS.md).
The September Node/Canvas slice and the Unity migration are retired (in git history).

## State

- Toolchain is user-local (Homebrew needs admin here): .NET 10 in `~/.dotnet`, Godot 4.8 mono in `~/.local/godot`.
- Engine (`engine/Dm.sln`, 1470 tests green on 2026-12-28): Rules (SRD 5.2.1 levels 1-5, 40 spells, 55 monsters,
  tactical AI), World (six map families, catalog, pathfinding, sight, light), Story (oracle, names, bible, fact
  store, context assembly, drama manager, export), Llm (Claude CLI + Ollama router), Knowledge (167 rule cards,
  rulings override layer), Campaign store, AdventureForge.
- First real adventure forged end to end: `docs/showcase/adventure-wow-001.json` (about 10 min on Opus high).
- Measured: a full DM turn through the Claude CLI is 10-16 s; narration must be streamed (first text ~6 s).
- Research-provisional answers to the expert interview: `docs/expert-review/research-answers-*.md`,
  `dm/policy/dm-policy.research-v1.json`. Decision: official errata go in `rulepack/srd-5.2.1/rules_patches.json`.
- Art direction: Quaternius megakits + ambientCG/Poly Haven PBR; 1 grid cell (5 ft) = 2 m. Raw downloads are
  local only (`game/assets/third_party`, 1 GB); used files are copied to `game/assets/kits`.
- In progress: GameSession + Director turn loop + CLI play; 3D level renderer; characters, animation, VFX.

## Next

Godot game shell on top of GameSession (menus, composer, narration, dice, combat HUD, journal), audio, then
long-play coherence evals and tuning. Shorten forge time (try lower effort).
