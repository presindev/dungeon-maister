# Technology research for the full Dungeon mAIster

Research date: **2026-09-12**. Status: **agent recommendation, not an owner-selected stack or an implemented migration**. Based on the repository, the owner's visual/gameplay feedback and official project documentation. This is a desk study and code inspection; no comparative engine benchmarks or new engine prototypes were run. Version and price observations are dated, not permanent promises.

## Recommendation

**Current synthesis:** [updated stack shortlist](stack-shortlist-01.md) and [desktop maintenance / Unity assessment](desktop-maintenance-01.md). The owner later excluded prototype reuse from selection criteria; the latest desktop-plus-demo recommendation is C#/Unity. Earlier recommendations below preserve the research progression and are superseded where they conflict with that shortlist.

**Latest core-language reassessment:** see [the dedicated engine language study](engine-language-research-01.md). Retaining TS below is a reuse proposal, not a demonstrated technical optimum. For a new desktop/Godot core, the revised preference is a plain C# domain library if a web demo may call hosted authority; the client can remain GDScript for web. Rust is a candidate for native/Wasm local execution. No owner language selection or migration has occurred.

**Follow-up under discussion (2026-09-12):** the owner raised a smaller browser demo alongside the installed full game, and asked about a dedicated custom engine. This is an exploratory requirement, not cancellation of desktop priority or authorization for a rewrite. If a shared browser demo is desired, revise the client recommendation to **Godot with typed GDScript**, subject to a dual-export prototype. The C# recommendation below was for desktop-only delivery; Godot 4's documented C# web-export restriction makes it unsuitable for a shared web/desktop client today. Another viable route is a TypeScript/Phaser client packaged for desktop, or separate clients sharing the authority at higher maintenance cost.

The recommended custom investment is the game's domain engine—deterministic rules, semantic objects/affordances, validated creative effects, world consequences, memory and branching persistence—on top of an established rendering/editor engine. Building a complete graphics/platform/toolchain engine is feasible but a distinct, much larger undertaking, with no measured need established here. Godot's [custom resources](https://docs.godotengine.org/en/stable/tutorials/scripting/resources.html) and [editor plugins](https://docs.godotengine.org/en/stable/tutorials/plugins/editor/making_plugins.html) offer a path for game-specific authoring without maintaining an engine fork.

A shared demo should be an explicitly packaged content subset with reduced optional visual effects, the same command semantics and versioned saves, and a tested demo-to-full import. Package filtering must exclude unused content, not merely hide menu entries. The desktop authority can run locally; the current Node/SQLite service cannot simply run inside the browser. A hosted demo would need a separately secured backend and bounded provider costs, or an explicit client-side authority port. A scripted showcase must not be presented as proof of free-form AI capability. No hosting, spending or implementation is authorized by this discussion alone. Rechecked [Godot web export](https://docs.godotengine.org/en/stable/tutorials/export/exporting_for_web.html) and [export options](https://docs.godotengine.org/en/stable/tutorials/export/exporting_projects.html).

**Owner decision, 2026-09-12:** “Prefer an installed desktop game.” Installed PC/Mac is now the primary target, superseding the earlier browser requirement.

My updated recommendation is to evaluate **Godot 4 with C# for the presentation client**, retaining **TypeScript/Node.js for authoritative rules and the DM service, and SQLite for local saves** initially. Typed GDScript remains an alternative. A later rules-language port is optional and needs a concrete benefit. The owner selected the platform, not an engine or an implemented migration.

Build a real asset/level pipeline and improve persistence before expanding campaign length. The browser comparisons below remain useful research, but no longer set the selection criteria. Phaser/TypeScript is a fallback if preserving the existing client outweighs Godot's authoring advantages. Browser-export restrictions no longer rule out C#.

If the direction becomes a fully 3D tactical RPG with rotating cameras and extensive vertical environments, reassess Godot versus Unity before producing a large art library.

## What actually needs to scale

The repository already separates commands, deterministic rules, scene visibility, presentation and storage. These boundaries are valuable across engines. The existing implementation is a 23×15 one-room scene, with a scripted DM and experimental mechanics. Its successful tests do not establish performance for a full adventure.

Code inspection found specific constraints:

| Current implementation | Consequence as scope grows | Recommended change |
| --- | --- | --- |
| `apps/game/game.js` owns DOM panels, transport, input and frame rendering in a compact module | More UI states and animation interruptions become difficult to maintain | Typed modules for transport, composer, panels, scene presentation and input; explicit lifecycle ownership |
| `canvas.getContext('2d')` and procedural drawing in `art.js` | We own camera, batching/caching, animation and content tooling | Engine-managed scene presentation and imported atlases; retain semantic asset IDs |
| `store.ts` serializes full state into each commit, including accumulated logs | Repeated history storage grows approximately quadratically as commands accumulate | Append events once; bounded state snapshots; indexed history and immutable branch roots |
| Client compares fresh log entries with nested `filter`/`some`; journal builds all matching rows | Increasing history adds avoidable CPU and UI work | Sequence cursors, incremental delivery and paginated/virtualized journals |
| One authored room and three topology variants | More rooms do not automatically produce unique adventures | Validated region/scene generation, stable identities and persistent causal consequences |
| Free-text interpretation is scripted | A new graphics engine does not expand creative comprehension | Evaluated model proposals constrained by explicit, executable world affordances |

Evidence: [implementation architecture](../ARCHITECTURE.md), [client](../../apps/game/game.js), [store](../../apps/service/store.ts), [product plan](../../PLAN.md), [owner direction](direction-02.md). The remaining bottlenecks are predictions to measure; no observed FPS ceiling or maximum campaign size is claimed.

“Bigger” has several independent meanings: more visible sprites, more stored world history, more content to author, more supported interactions, and more simultaneous players. These need different solutions. A local game containing thousands of historical NPCs does not need to render or simulate every NPC each frame.

## Engine comparison

The suitability judgments below are specific to this project, not universal engine rankings.

| Candidate | Language we would write | Best use here | Main cost or limitation | Judgment |
| --- | --- | --- | --- | --- |
| **Phaser 4** | TypeScript | Browser 2D RPG with DOM dialogue and existing Node authority | Extra work for advanced occlusion, authoring conventions and true 3D | Former browser recommendation; now a fallback |
| **Godot 4** | Typed GDScript or C# | Installed 2D/2.5D RPG with integrated scene and animation tools | UI rewrite, cross-language contracts; C# web-export restriction | **Preferred for the selected desktop target** |
| **Unity** | C# | Larger 2D/3D production benefiting from its editor and rendering pipeline | Greater project/tooling footprint, subscription eligibility and migration work | Shortlist for a stronger 3D/platform requirement |
| **Unreal** | C++ and Blueprints | High-end 3D environments and presentation | Considerable workflow and integration change for our current 2D scope | Do not adopt merely because the world grows |
| **PixiJS** | TypeScript | Custom GPU-accelerated 2D renderer with a deliberately bespoke game layer | More scene/game tooling remains ours | Good renderer; less compelling than Phaser here |
| **Babylon.js** | TypeScript | Browser 3D with cameras, materials, picking and animation | A 3D content pipeline and RPG authoring still need building | Preferred additional candidate if browser + 3D becomes mandatory |
| **Defold** | Lua | Compact cross-platform 2D production | Another language and client rewrite without an established project-specific advantage | Credible alternative, outside the final two |
| **MonoGame** | C# | Code-led custom desktop game framework | We would still own much of the missing production tooling | Capable, but does not solve our main workflow problem |
| **Bevy** | Rust | Team deliberately investing in an ECS-oriented engine workflow | Official documentation warns of missing features and recurring breaking changes | Avoid that additional maintenance burden here |

### Phaser: the least disruptive production path

Phaser is explicitly a browser-focused 2D framework supporting JavaScript and TypeScript. Its game systems cover animation, scenes, input, textures and sound. We can preserve the DOM composer and existing service boundary while replacing world presentation. Its documentation does not position it as a built-in 3D or direct modern-console solution. [Phaser overview](https://docs.phaser.io/), [game systems](https://docs.phaser.io/phaser/concepts/game).

The release archive currently lists **4.2.1, released July 9, 2026**, whereas many tutorials still teach Phaser 3. A new evaluation should pin Phaser 4 and compatible plugins; do not mix old rendering APIs with current ones. Phaser 4 introduces a redesigned WebGL renderer, and 4.2 adds capabilities including textured meshes and stencil rendering. These are available capabilities, not benchmark evidence for our game. [Release archive](https://phaser.io/download/phaser4), [4.2 rendering additions](https://phaser.io/news/2026/06/phaser-v4-2-0-released).

Phaser Editor also provides visual scenes, prefabs, animation tooling and Tiled support; Phaser is not limited to hand-positioning everything in code. Evaluate that workflow against an external level editor, with editor/add-on costs checked separately from the framework. [Editor documentation](https://docs.phaser.io/phaser-editor).

Our custom work would still include semantic world generation, height-aware routes, gameplay visibility, roof hiding, selection through overlapping objects, and interruption-safe animation. Engine physics must not take over authoritative rules or RNG. GPU graphics alone will not fix weak silhouettes or repetitive map composition.

### Godot: the strongest reason to change client technology

Godot offers reusable scenes/resources, a dedicated 2D pipeline, tilemap editing, UI tools and 3D capability in one editor. That fits a future artist/designer workflow and reduces the number of tools we must integrate ourselves. Godot's own showcase includes substantial released games, but those examples do not establish our budget or performance. [Godot features](https://godotengine.org/features/).

Its 2D lighting supports point/directional lights and authored shadow occluders. This would help create atmospheric interiors and readable depth. We would still calculate what the player is allowed to know in our authoritative scene projection; a renderer's shadow is not a rule about visibility. [2D lighting documentation](https://docs.godotengine.org/en/stable/tutorials/2d/2d_lights_and_shadows.html).

The critical export constraint is current **Godot 4 C# projects cannot export to the web**. The documented web path uses WebAssembly and WebGL 2 through the Compatibility renderer; threading, audio and browser integration have platform-specific restrictions. Therefore “Godot + C# + browser” is not a supported plan today. Typed GDScript is the viable Godot shortlist for retaining web delivery. [Godot web export](https://docs.godotengine.org/en/stable/tutorials/export/exporting_for_web.html).

For desktop-only C#, Godot uses .NET and requires the .NET SDK for development. TypeScript cannot simply be imported into C#: retain a versioned service protocol first, or explicitly port the pure rules library with golden compatibility tests. [C# setup and limitations](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_basics.html).

Godot would require recreating the composer, focus/draft behavior, menu, journal and inventory with its UI system, plus managing a local Node sidecar if the authority stays in TypeScript. These are material costs. A web export would need a reachable service; it cannot silently run our Node/SQLite server inside a browser.

### Unity and Unreal: capability does not determine suitability

Unity supports a real 2D lighting pipeline, including sprite normal maps and shadows. It deserves evaluation if we choose a 3D or hybrid production where its tooling provides a concrete advantage. Its web target still has limitations; Unity 6.0 documentation specifically describes unsupported managed C# threads and keyboard-layout mapping issues. Test the exact release and Spanish input, rather than assuming desktop behavior carries over. [Unity 2D lighting](https://docs.unity3d.com/6000.0/Documentation/Manual/urp/2d-index.html), [Unity 6.0 web limitations](https://docs.unity3d.com/6000.0/Documentation/Manual/webgl-technical-overview.html).

Unreal can make 2D games: Paper 2D includes sprites, flipbook animation and tilemap tools. My rejection is a scope/production judgment, not a claim that Unreal cannot render this game. Its greater attraction would be a future high-end 3D art direction. We have not established a supported browser deployment path for the proposed Unreal option and should not count one as available. [Epic's Paper 2D overview](https://dev.epicgames.com/documentation/en-us/unreal-engine/2d-in-unreal-engine).

### Other candidates

PixiJS supplies WebGL/WebGPU rendering, asset loading and visual effects. Choosing it would be reasonable if we specifically wanted to assemble our own game framework, but that is close to the maintenance responsibility we are trying to reduce. [PixiJS introduction](https://pixijs.com/8.x/guides/getting-started/intro).

Babylon.js supplies a 3D scene graph, lights, animation, picking and WebGL/WebGPU support. It shows why TypeScript itself is not a 2D-only or prototype-only choice. My preference for it in a browser-3D evaluation is architectural fit, not a claim it will automatically achieve a target FPS. [Babylon specifications](https://www.babylonjs.com/specifications/).

Defold combines a Lua runtime, visual tools, atlases, particles and multiple deployment targets. MonoGame supplies a C# framework and supported desktop/mobile/console paths, with console authorization required. Both can support serious games; neither currently provides a clearer advantage for this repository than the two shortlisted options. [Defold overview](https://defold.com/product/), [MonoGame overview](https://monogame.net/).

Bevy's Rust/ECS approach is appealing for simulation-heavy engineering, but its own introduction warns about stability and migration demands. Introducing Rust across the whole game now would spend effort before we have measured a language-related limitation. [Bevy introduction](https://bevy.org/learn/quick-start/introduction/).

## Language choices

**Keep TypeScript for the authoritative service and deterministic rules.** Strict types, clear domain boundaries and runtime input validation are the immediate needs. TypeScript's types do not validate incoming JSON automatically. Convert growing browser modules to TypeScript, rather than preserving their current compressed JavaScript structure.

**Choose the client's language with the engine.** TypeScript for Phaser/Babylon; typed GDScript for Godot with web compatibility; C# is a reasonable desktop Godot/Unity choice. GDScript does not imply that the renderer is implemented in slow script: the engine performs rendering work. Likewise, using C# or C++ does not repair an inefficient storage algorithm.

**Use Rust/C++ only for measured hot paths or an engine that requires them.** Candidate hot paths might eventually be procedural geometry, large navigation searches or visibility calculations. First improve algorithms, bound active data and profile. A native/Wasm boundary creates serialization, build and debugging work of its own.

**Python can remain an offline tooling option**, not another mandatory runtime service. Model APIs do not require us to rewrite the game in Python. Provider quality, failure recovery and context assembly are separate decisions from graphics and scripting languages.

Node's event loop must remain responsive: CPU-heavy generation and large synchronous serialization need bounded work or workers; asynchronous API calls alone do not solve CPU stalls. Keep write authority ordered even if generation runs elsewhere. [Node guidance on blocking work](https://nodejs.org/en/learn/asynchronous-work/dont-block-the-event-loop).

## Graphics and content production

First settle the projection at playable scale. The owner's references indicate expressive, authored art; they do not settle overhead versus isometric or require full 3D.

| Presentation | Production implication | Suggested engine shortlist |
| --- | --- | --- |
| Overhead 2D | Sprite/tile kit, purposeful environments, fewer view directions | Phaser / Godot |
| Isometric sprites | More directional animation, sorting and occlusion work; semantic height remains separate | Godot / Phaser |
| 2D characters in a 3D environment | Models/materials plus sprite animation; lighting and camera need a coherent style | Godot / Unity; Babylon for browser |
| Fully 3D with rotating camera | Modeling, rigging, animation, materials and substantially more visual QA | Godot / Unity; Unreal if production goals justify it |

Recommended authoring pipeline:

1. Produce one cohesive location kit, four readable characters and a small expression/animation set. Define scale, pivots, direction names, sockets, material palette and visual states.
2. Store source art separately from generated atlases. Aseprite supports automated texture/JSON export; use it if available/licensed. Krita is a free illustration option for portraits and painted assets. Neither tool is a substitute for consistent art direction. [Aseprite CLI](https://www.aseprite.org/docs/cli/), [Krita](https://krita.org/en/).
3. For Phaser, start with Tiled for rooms, object placement and semantic annotations. It supports orthogonal and isometric maps and custom metadata. LDtk is a credible alternative if we settle on overhead: it emphasizes top-down/platform layouts and explicitly excludes isometric support. For Godot, evaluate its native tilemap workflow before adding an external importer. [Tiled introduction](https://doc.mapeditor.org/en/stable/manual/introduction/), [LDtk](https://ldtk.io/), [Godot tilemaps](https://docs.godotengine.org/en/stable/tutorials/2d/using_tilemaps.html).
4. Compile editor data into a versioned engine-independent scene description: stable IDs, walkable surfaces, doors, interaction anchors, height/connectivity and art references. Validate it before loading. The same compiler should accept permitted generator output.
5. Stream nearby scene assets; unload unused textures; retain persistent IDs and outcomes. Generate variation from validated modules and explicit affordances, with recorded changes over time.

Jumping, climbing, burning or moving an object needs a world model describing what that object permits. A pretty rope sprite or physics joint cannot decide whether a rope is attached, reachable or strong enough. This is a major creative-freedom investment independent of the engine. Combat and rules expansion remain deferred under the owner's existing instruction.

## Saves, world simulation and AI

Keep SQLite for the local single-player product. Its official guidance identifies application-local storage as a good fit and explains the single-writer constraint. Move to a server database such as PostgreSQL when a hosted product needs multiple concurrent writers or other concrete operational requirements; campaign length alone does not force that move. [SQLite use cases](https://sqlite.org/whentouse.html).

Proposed persistence redesign:

- Store commands, resolved events, RNG results, accepted rulings and delivered text once, atomically with the branch head.
- Keep bounded active-state snapshots periodically and at important boundaries. Separate historical text from repeatedly serialized state.
- Give branches an immutable root independent of user-deletable bookmarks. Preserve alternate futures with shared ancestry rather than copying entire logs.
- Build explicit reducers and schema migrations; rebuild projections from recorded outcomes without making new model calls or rerolling dice.
- Index facts by world, branch, entity, visibility and time. Load distant regions lazily; advance offscreen consequences through scheduled domain events.
- Persist model-job identity, input revision and status. Validate a returned proposal against the still-current state; handle cancellation, reload and retry without duplicate effects.

These changes must preserve exact retries, draft/speaker context and save compatibility. Migrate copies, never overwrite player saves as part of an engine trial. The existing archive-root limitation makes fixture coverage especially important.

For AI, preserve one provider-neutral adapter and an explicit budget boundary. The engine accepts validated proposals, never model-written code. Context should include selected exact state and relevant memories rather than the entire campaign. Static rules knowledge, campaign facts and discretionary precedents stay separate. This research does not approve a graph, an SRD rulepack, a provider or paid calls.

## Distribution and tooling

For browser delivery, use Vite to build typed client modules and production assets. It supplies a dev server and production bundling; it does not replace our authoritative service. Keep the current local launch path during development. A public browser release would require a separately designed authenticated backend, deployment and provider credential boundary; do not expose today's loopback service. [Vite guide](https://vite.dev/guide/).

A Phaser game can become an installed application without a full engine rewrite. Electron has a Chromium-based multi-process model and a Node main process, making it a plausible packaging path for our code. Prefer a dedicated authority process and narrow IPC interface; check compatibility between Electron's bundled Node and our current native TypeScript/SQLite usage. Bundle compiled code or a pinned sidecar if required. [Electron process model](https://www.electronjs.org/docs/latest/tutorial/process-model).

Tauri uses the operating system's webview and Rust integration. Its potential footprint advantage comes with differing webview behavior and extra integration work for our Node service. Benchmark the actual game package, not an empty-app size. I would evaluate Electron first for this repository, while keeping Tauri as an option if footprint becomes a measured issue. [Tauri architecture](https://v2.tauri.app/start/).

For Godot desktop, package the client and local authority together with controlled startup/shutdown and crash recovery. A player should never need to install Node or run npm. Installed delivery does not imply an offline AI DM: online provider access is a separate product requirement.

Retain headless rule/store tests and add actual rendering/input coverage. Playwright supports Chromium, Firefox and WebKit automation for a browser client; actual Safari and target hardware still need manual checks. Test Spanish text, keyboard layouts, focus, draft preservation and interruptions. GPU screenshots and frame timings must be reported separately from mocked Canvas tests. [Playwright documentation](https://playwright.dev/docs/intro).

## Cost and ownership

Phaser and Godot use MIT licenses; preserve the required notices. Optional editors, plugins, assets and services have their own terms. [Phaser license](https://phaser.io/download/license), [Godot license](https://godotengine.org/license/).

Unity's current 2026 page lists Personal eligibility around the $200,000 annual revenue/funding threshold and Pro at **$2,310 per seat/year prepaid**, with regional/tax differences. Its proposed Runtime Fee was canceled. Eligibility depends on the applicable terms and organization, not merely this game's sales. [Unity 2026 pricing](https://unity.com/products/pricing-updates), [eligibility details](https://unity.com/pages/license-compliance).

Epic describes standard game royalties as **5% of qualifying lifetime gross product revenue above the first $1 million**, with exclusions and potential discounts, including a qualifying 3.5% program. Those are a starting comparison, not a full calculation for a future release. [Epic royalty explanation](https://www.unrealengine.com/news/unreal-engines-improved-royalty-reporting-system).

The larger unknown cost here is production: art, animation, content tools, save migrations, QA and model usage. There is no evidence yet for an honest fixed full-migration estimate. No installs, purchases, paid API experiments or engine changes were made for this report.

## A concrete decision experiment

Following the desktop decision, first evaluate Godot/C# against the existing playable behavior before a full client migration. A separate Phaser implementation is optional if Godot fails the criteria or migration costs prove excessive. Use a fixed synthetic scene, original shared assets, identical visible-state inputs and a mocked delayed DM. Do not expand combat or call a model.

Deliver the same tasks in both candidates: camera pan/zoom, four animated characters, selection behind an occluding wall, changing light, fog, door interaction, transition between two rooms, inventory/journal and the uninterrupted free-text composer. Connect to the existing local authority using temporary saves to verify retry/restore behavior. Record time spent reaching each feature, including tooling setup and asset edits.

Provisional tests, **not measured results or promises**:

| Concern | Experiment | Proposed acceptance |
| --- | --- | --- |
| Rendering | 1080p representative scene, then 4× visible-object stress fixture; equal effects/resolution | Target 60 FPS; report median/p95/p99 frame times, hitches and device details |
| Input | Type while opening panels, moving and receiving a delayed interruption | No lost draft, wrong speaker, duplicated submit or blocked composer; local feedback under 100 ms |
| Content workflow | Add a room, replace a character and adjust one animation | Document steps and elapsed work; no rules edit required for visual replacement |
| Loading | Cold/warm start and repeated room transitions | Report download/install size, load time, peak/resident memory and texture release |
| Persistence | Synthetic 10k and 100k event campaigns, using the storage redesign when available | Target under 3 s local load; report size growth and commit latency; preserve exact results |
| Recovery | Close during travel, simulate model delay, retry a command, restore a bookmark | Same committed outcomes; preserved futures; no rerolls or duplicate effects |
| Visual quality | Actual-size screenshots and brief playtest | Owner can read actors, paths, interactions and elevations; approval comes from viewing, not draw-call tests |

Run on the owner's Mac plus a representative Windows machine with integrated graphics where available; record CPU/GPU, RAM, OS, engine/build version, browser and display scale. Missing hardware coverage remains explicitly unverified. Compare release builds, not editor FPS against a production browser build. Avoid vendor empty-project and sprite-only benchmarks as a proxy for this workload.

Select **Phaser** if browser delivery remains important and it meets the interaction, visual and authoring criteria. Select **Godot** if installed delivery is preferred and its editor demonstrably makes content production easier without losing the composer/recovery behavior. If both pass, prefer the lower total production and migration cost. Reconsider the shortlist if a full 3D scene becomes necessary to express the desired movement and camera.

## Migration order after selection

1. Preserve the current playable client and establish portable command/projection/save fixtures.
2. Add the candidate client separately, using the same authority. Keep the renderer optional until feature parity is demonstrated.
3. Establish the source-art, room-authoring and validated content-export pipeline.
4. Implement and verify the persistence redesign before expanding to long campaigns; use copy migrations and explicit compatibility versions.
5. Replace the default client only after actual visual/input tests and recovery checks pass. Then expand scenes and content.
6. Consider a rules-language port only if packaging, platform support or measured performance warrants it. Port recorded semantics, integer/RNG behavior, ordering and canonical serialization deliberately; do not infer parity from similar-looking source code.

This preserves useful engineering while replacing the prototype parts that are expensive to grow. The recommendation's confidence is high on the need for better authoring/persistence, moderate on Godot/C# until a representative desktop scene test is available, and deliberately low on any unmeasured performance claim.
