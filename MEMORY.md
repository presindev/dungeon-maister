# Dungeon mAIster — current state

**Updated:** 2026-12-28. History before this date: `docs/archive/2026-09/` and git.

## Direction

Restarted on Godot 4.8 .NET (3D) with a new headless C# engine. Owner decisions are in [AGENTS.md](AGENTS.md).
The September Node/Canvas slice and the Unity migration are retired (in git history).

## State

- Toolchain is user-local (Homebrew needs admin here): .NET 10 in `~/.dotnet`, Godot 4.8 mono in `~/.local/godot`.
- `engine/Dm.sln`: `Dm.Core` (Common done; Rules, World, Story, Llm in progress), `Dm.Cli`, tests.
- `game/`: Godot project builds, runs, and saves screenshots (`DM_SCREENSHOT=<path>`).
- Verified: `claude -p` with `--json-schema`, no tools, neutral directory answers in about 2.5 s (Haiku, Sonnet).
- Research: `docs/research/` (tech stack, DM architecture, ICM and knowledge organisation).

## Next

Director (turn loop, bible generation), campaign save, CLI play, then the 3D level builder, characters, UI.
