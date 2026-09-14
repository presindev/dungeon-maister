# Technology decision brief

2026-09-12. Current decision entry point. This is a substantive discussion summary, not a verbatim transcript. **Owner selected option A: our C# gameplay engine + Unity.** No migration or comparative benchmark has been performed; no hosted deployment or paid service is authorized by this selection.

Version proposal following the owner's Unity 6 versus pre-6 question: **Unity 6.3 LTS**, with a maintained exact patch pinned at setup and URP 2D presentation. Unity recommends 6.3 LTS for new/mid-cycle productions and lists support through December 2027. This favors a supported baseline and avoids starting on an older line without a specific compatibility need. [Official release/support policy](https://unity.com/releases/unity-6/support), [6.3 LTS announcement](https://unity.com/blog/unity-6-3-lts-is-now-available). Exact patch is not selected or installed.

## Requirements and priorities

- Owner prefers an installed full game, with a smaller browser demo that is easy to share and try. A full-web product was separately compared.
- Our own dedicated gameplay engine is mandatory. It owns deterministic rules, validated creative actions, world consequences and persistence; established presentation/platform tools complement it.
- Existing TS code is not a selection advantage; migration is acceptable at this early stage.
- Visual references: Castle Crashers, Owlboy, Stardew Valley and Spirittea; predominantly 2D, with depth/elevation explored but true 3D not selected.
- Windows, Linux and macOS maintenance matters. Owner expects AI-led maintenance; this still requires target-platform execution, test infrastructure and account/budget ownership.
- Demo offline capability, exact OS/hardware support, distribution store, paid infrastructure and model provider remain undecided. Browser simulation and offline generative AI are different questions.

## Final options offered for decision

| Rank | Full web product | Main reason |
| --- | --- | --- |
| 1 | TS custom engine + Phaser + Node backend | Direct fit for 2D browser play and text-heavy UI |
| 2 | C# custom engine + Unity | Integrated authoring and browser-compatible core, with a desktop route |
| 3 | TS custom engine + Babylon.js + Node backend | Stronger choice if genuine 3D is selected |

| Rank | Full desktop product plus browser demo | Main reason |
| --- | --- | --- |
| 1 | C# custom engine + Unity | Integrated 2D workflow, native desktop builds and compatible C# web demo |
| 2 | C# custom engine + Godot with shared GDScript presentation | Strong 2D authoring; web client calls hosted C# authority |
| 3 | TS custom engine + Phaser + Electron | Shared web/desktop delivery, with packaging overhead and more bespoke authoring |

Agent recommends desktop option 1. All preserve ownership of the custom core. Rankings are project-fit judgments, not performance measurements. Unity's browser target still needs platform adapters, content filtering and loading tests. Godot option 2 is not a direct C# web export. Hosting/AI costs require separate authorization.

## Discussion coverage and detailed reports

- [Broad technology research](technology-research-01.md): engines/frameworks, graphics/content, scaling, persistence, costs, migration and proposed validation. Early recommendations are historical and superseded by this brief and the current shortlist.
- [Language research](engine-language-research-01.md): TS, C#, Rust, C++, GDScript and Go; native/browser hosting, deterministic compatibility and save migration.
- [Current shortlist](stack-shortlist-01.md): both top threes, rejected alternatives and primary sources.
- [Maintenance and Unity assessment](desktop-maintenance-01.md): OS differences, AI workflow, Unity versus Three.js and Unity's 2D suitability.
- [Visual reference study](art-reference-study-01.md): inspected art, visual goals and limits of the comparison.

The reference-game technology discussion also matters: custom games need not implement graphics/platform infrastructure from scratch. Earlier discussion identified Castle Crashers with a custom engine and C++ studio evidence (not version-specific proof), Owlboy with custom XNA/FNA technology, Stardew Valley with C#/XNA then MonoGame, and Spirittea with GameMaker (GML inferred from that ecosystem). These are historical examples, not a mandate to copy their stacks. Retain the uncertainty around exact languages/versions; no new source-level audit of these games was performed.

Reconfirmed sources for that history: [Stardew Valley's official 1.5.5 announcement](https://www.stardewvalley.net/stardew-valley-1-5-5-released-on-pc/) documents the XNA-to-MonoGame transition; [Spirittea developer's post](https://www.reddit.com/r/PixelArt/comments/ej8ng2) confirms GameMaker Studio 2. The earlier Owlboy discussion referred to the April 28, 2022 FNA update; exact primary-link provenance and the Castle Crashers language evidence are not fully preserved in these reports. Do not present those details as a newly verified exhaustive implementation inventory.

Three.js remains viable for bespoke 3D/browser presentation; it missed the final shortlist because Phaser better matches current 2D needs and Babylon supplies more surrounding 3D facilities. Rust remains viable for demonstrated native/Wasm requirements; added integration has no measured payoff here yet. Neither documentation quantity nor AI-generated code volume is proof of lower lifetime maintenance.

Next step after the owner's stack selection is version/setup and a representative scene, deterministic/save compatibility checks and actual desktop/browser builds. Preserve the current prototype and saves during that work. Knowledge review and paid-model authorization remain separate gates.
