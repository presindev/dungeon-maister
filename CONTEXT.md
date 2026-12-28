# Where to go

Routing only; content lives in the linked places.

| Task | Start in | Also read |
| --- | --- | --- |
| Rules, combat, characters, monsters | `engine/src/Dm.Core/Rules/README.md` | `rulepack/srd-5.2.1/README.md`, `knowledge/srd/` |
| Rules data (spells, monsters, items) | `rulepack/srd-5.2.1/README.md` | SRD text in `knowledge/srd/` |
| Maps, pathfinding, sight, object catalog | `engine/src/Dm.Core/World/README.md` | `worldpack/catalog.json` |
| Campaign variety, bible, facts, memory, pacing | `engine/src/Dm.Core/Story/README.md` | `docs/research/dm-architecture.md`, `docs/research/icm-and-knowledge-organization.md` |
| Model providers (Claude CLI, Ollama) | `engine/src/Dm.Core/Llm/README.md` | `dm/models.json`, `docs/research/llm-provider-spike.md` |
| DM turn loop, prompts, adjudication | `engine/src/Dm.Core/Director/` | `dm/` (charter, tasks, policy), `docs/expert-review/research-answers-dm-craft.md` |
| Saves, campaign state | `engine/src/Dm.Core/Campaign/` | `PLAN.md` §12 |
| 3D presentation, UI, shaders, audio | `game/README.md` | `docs/research/tech-stack.md`, `game/assets/ASSETS.md` |
| Text-mode play and evals | `engine/src/Dm.Cli/` | `evals/` |
| What the expert was asked / provisional answers | `docs/expert-review/` | `PLAN.md` §3, §14 |

Folders: `engine/` headless C# · `game/` Godot project · `rulepack/` rules data · `worldpack/` map catalog, oracle
tables, names · `dm/` prompts, policy, model routing · `knowledge/` extracted SRD text · `evals/` cases ·
`docs/research/` studies behind the design · `docs/archive/` the retired September prototype · `var/` local saves
and exports (ignored).
