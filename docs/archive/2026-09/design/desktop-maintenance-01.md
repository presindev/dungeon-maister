# Desktop maintenance, AI workflow and Unity's 2D fit

Discussion synthesis, 2026-09-12. Based on the conversation and primary sources checked during it. No candidate engine was installed, benchmarked or selected by the owner. Current implementation remains the original prototype.

## Current recommendation and owner constraints

The owner prefers a full desktop game with an easily shared browser demo, requires our own gameplay engine, instructs us not to favor existing TypeScript code, and expects AI to perform maintenance. The latest agent preference is a renderer-independent C# gameplay library complemented by Unity. The [updated shortlist](stack-shortlist-01.md) records the alternatives for both full-web and desktop-plus-demo scenarios.

Unity's position is a judgment about integrated content production and desktop/web delivery, not evidence that it executes this game's rules faster than TypeScript or Rust. A representative scene and compatibility experiment remain necessary before adoption.

## Unity versus our engine plus Three.js

Both combinations preserve our ownership of deterministic rules, semantic interactions, model validation, consequences and saves. Unity supplies integrated scenes, animation, asset workflows and desktop build support. Three.js supplies a flexible 3D rendering library; more surrounding game facilities, authoring tools and desktop packaging must be assembled. Its own [game-development manual](https://threejs.org/manual/en/game.html) explicitly distinguishes a 3D library from a game engine.

Three.js has real advantages for browser presentation, HTML/CSS dialogue interfaces and deliberately bespoke 3D workflows. It can support a substantial game. For our predominantly 2D references, Phaser or PixiJS is a more direct web presentation candidate. AI maintenance does not make custom tooling free: additional systems still require tests, documentation and compatibility work. Neither approach eliminates per-platform verification.

## Fit for our 2D references

Unity's [2D facilities](https://unity.com/features/2d) include sprites, atlases, tilemaps, animation and 2D lighting. The proposed starting point is its URP 2D Renderer, with pixel-perfect camera/texture settings if pixel art is selected. Overhead tiled worlds, detailed layered pixel scenery and expressive illustrated sprites are all compatible approaches. This is not a claim that Stardew Valley, Spirittea, Owlboy or Castle Crashers used Unity.

Our core determines legal movement, collisions relevant to rules, visibility and outcomes. Presentation animates those outcomes; decorative lighting or built-in physics must not silently replace authoritative mechanics. Art quality still depends on assets, direction and animation. Unity's larger editor/package surface is a tradeoff; 2D capability is not the concern.

## Windows, Linux and macOS maintenance

Maintain one shared game plus platform adapters, packages and tests. Qualitative assessment: moderate ongoing work with occasional difficult platform bugs. No measured maintenance hours, staffing replacement percentage or budget is claimed.

| Area | Work and risks |
| --- | --- |
| Shared domain logic | Low additional per-OS work when headless and independent of engine/platform APIs |
| Saves and upgrades | Version compatibility, atomic updates, old campaign fixtures and branch/interruption preservation |
| Rendering/audio/input | GPU/driver differences, scaling, keyboard layouts, controllers and window behavior |
| Windows release | Packaging, update behavior and signing/reputation considerations |
| macOS release | Architecture targets, signing, notarization and supported OS versions |
| Linux release | Defined distribution/driver/window-system baseline; do not promise every configuration |
| Browser demo | Separate runtime, API/storage/networking constraints and download/startup budgets |
| Engine/plugins | Pinned versions, controlled upgrades and regression evidence |

Unity's [system requirements](https://docs.unity3d.com/6000.0/Documentation/Manual/system-requirements.html) define supported configurations. Building an executable is not evidence that it renders or plays correctly on the target OS. Apple documents [Developer ID signing and notarization](https://developer.apple.com/developer-id/) for distribution outside its store. Unity documents [browser limitations](https://docs.unity3d.com/Manual/webgl-technical-overview.html).

## What AI-led maintenance requires

AI can investigate failures, implement fixes, run tests and prepare releases when connected to appropriate tools. Reliable operation needs a headless core test suite; repeatable [command-line builds](https://docs.unity3d.com/6000.0/Documentation/Manual/build-command-line.html); actual per-OS launch/input/render/save tests; representative hardware access; useful logs/screenshots/crash evidence; controlled dependency upgrades; and recoverable releases.

Build runners alone do not prove GPU compatibility. An agent confined to one Mac cannot certify Windows/Linux behavior without access to those environments. Human ownership remains for accounts, budgets, distribution decisions and acceptance of the gameplay experience. Signing can be automated after credentials and accounts are configured. Fully unattended, indefinite maintenance is not promised.

Infrastructure and AI usage may incur costs; no budget is estimated or authorized here. Establish cross-platform build/test coverage from the first candidate playable milestone rather than treating ports as end-of-project work. The maintenance pipeline described here is proposed, not implemented.
