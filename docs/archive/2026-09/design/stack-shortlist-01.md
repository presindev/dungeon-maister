# Complete stack shortlist

2026-09-12. Agent recommendations, not owner selections. Supersedes ambiguous comparisons of a standalone browser product with a companion demo. The owner explicitly requested two scenarios: (1) full web game; (2) full desktop game with an easily shared browser demo. These are qualitative project-fit rankings, not comparative benchmark results.

Assumptions: the current 2D/sprite-oriented references remain the visual baseline; true 3D is optional, not a settled requirement. The custom engine owns rules, semantic interactions, validated creative effects, consequences and persistence. Reusing presentation frameworks does not surrender this ownership. Easy-to-share means a URL with no installation; it does not yet mean offline play or zero hosting.

## Full web game

Updated after the owner instructed us to ignore existing TypeScript code and migration cost. The rankings below reflect the latest recommendation; earlier Godot-first desktop advice is superseded. See [maintenance and Unity assessment](desktop-maintenance-01.md).

| Rank | Combination | Reason | Principal cost |
| --- | --- | --- | --- |
| 1 | Independent TypeScript core + Phaser presentation + Node authority and database | Best direct fit for a browser-based 2D RPG and text-heavy DOM interface; Phaser supplies scenes, animation, cameras and tilemaps; ranking does not depend on existing code | More bespoke content/editor work than an integrated desktop engine; true 3D would change this choice |
| 2 | Independent C# core + Unity presentation | Integrated authoring and a desktop path; compatible core code can execute within the browser build | Browser API/storage adapters and loading/memory budgets need validation; web support is not unrestricted .NET support |
| 3 | Independent TypeScript core + Babylon.js presentation + Node authority and database | Best alternative here if the world needs real 3D, elevation, lighting and camera rotation; broader built-in scene/game facilities than a bare renderer | More 3D asset/tooling work; unnecessary complexity for a purely sprite-based world |

The browser client receives public projections; server state and provider credentials stay server-side. A local TypeScript simulation can share pure core code, but the current Node/SQLite host needs separate browser storage/platform adapters. Hosting is an architectural proposal, not spending/deployment authorization.

## Full desktop game with a shareable web demo

| Rank | Combination | Desktop and demo route | Principal cost |
| --- | --- | --- | --- |
| 1 | Independent C# core + Unity presentation | Native desktop build; Unity Web build includes a browser-compatible subset of the same core and content | Browser APIs, storage and networking need adapters; download/startup and memory budgets need testing; Unity package/runtime restrictions apply |
| 2 | Independent C# core + Godot, with shared presentation scenes/scripts in typed GDScript | Desktop .NET build embeds the core; web-compatible Godot client calls the same core in a hosted .NET service | Explicitly separate desktop/web compositions; hosted demo and transport adapter required; not direct C# web export |
| 3 | Independent TypeScript core + Phaser + Electron for desktop | Desktop packages the web presentation and local Node authority; browser demo reuses presentation and calls hosted Node authority, or uses a deliberately adapted local core | Chromium/Node packaging footprint; custom authoring workflow; less attractive if advanced 3D becomes central |

Unity narrowly ranks first when evaluating the complete desktop-plus-demo delivery and production workflow without credit for prototype reuse. Godot remains a strong 2D alternative if a hosted demo authority is acceptable. The Electron route remains attractive for shared delivery, independent of existing code. These are qualitative recommendations, not demonstrated performance victories or owner selections.

## Other candidates considered

Three.js remains a strong renderer, but its own manual distinguishes a 3D library from a game engine. For this project, Phaser provides more relevant 2D infrastructure and Babylon supplies more of a 3D game's surrounding systems. Three.js would rise for a deliberately bespoke rendering workflow or existing team expertise; documentation volume alone does not establish that benefit.

PixiJS is an attractive 2D renderer, but Phaser reduces the presentation systems we must assemble. Rust offers native/Wasm core potential, but ownership, platform adapters and Godot binding integration are additional work without a measured current requirement. The godot-rust web path is experimental. C++/MonoGame offer control with more tooling responsibility; Unreal is a poor default for the current 2D emphasis. Defold/GameMaker remain capable 2D options, but would add language/runtime and domain-integration changes without an established advantage over the finalists. No option was rejected as incapable of a substantial game.

Before adopting any combination, validate one representative scene, a deterministic command/save compatibility trace, a fresh desktop package and a cold browser launch. Test composer/input, demo-to-full save transfer and asset filtering. None of those cross-engine checks has been performed in this desk study.

## Primary sources

- [Phaser facilities](https://phaser.io/why-phaser)
- [Godot C# support and web restriction](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_basics.html)
- [Godot web export constraints](https://docs.godotengine.org/en/stable/tutorials/export/exporting_for_web.html)
- [Unity 2D tools](https://unity.com/features/2d)
- [Unity web technical limitations](https://docs.unity3d.com/Manual/webgl-technical-overview.html)
- [Babylon.js specifications](https://www.babylonjs.com/specifications/)
- [Three.js game-development manual](https://threejs.org/manual/en/game.html)
- [Electron packaging architecture](https://www.electronjs.org/docs/latest)
- [PixiJS](https://pixijs.com/)
- [Rust/Godot experimental web support](https://godot-rust.github.io/book/toolchain/export-web.html)

See also [core language research](engine-language-research-01.md) and [broader technology study](technology-research-01.md). Current game implementation is unchanged.
