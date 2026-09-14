# Language for our dedicated gameplay engine

Research date: 2026-09-12. Agent assessment, not an owner-selected language or migration. Official documentation and repository inspection; no comparative performance benchmarks or candidate implementations were run.

## Recommendation

**Later discussion:** the owner excluded prototype reuse from selection criteria. The [current stack shortlist](stack-shortlist-01.md) now prefers C#/Unity for desktop plus web demo; the domain-library principles below remain applicable. See [maintenance and 2D assessment](desktop-maintenance-01.md).

TypeScript was recommended to preserve the working rules/service implementation and its browser-compatible domain code. That is a migration-cost argument, not evidence that TypeScript is the best language for a new desktop engine.

For the owner's desktop priority, my preferred new-build combination is **a plain C# gameplay library plus Godot presentation**, provided a browser demo may use a hosted authority. Keep the core independent of Godot classes, scene trees and frame timing. This revises the earlier assumption that a possible web demo necessarily favors retaining TypeScript authority. It does not select or implement a rewrite.

**Rust is the strongest alternative when native performance, allocation control and running the same core locally in a browser become explicit priorities. TypeScript remains the most economical fit if Three.js/Babylon.js becomes the presentation choice.** All three can support a substantial game. No evidence currently demonstrates that TypeScript execution speed is a project bottleneck.

## What we are choosing

Our own engine covers deterministic actions, semantic world interactions, validated model proposals, consequences and branching persistence. The renderer owns sprites, cameras, animation and visual effects. Choosing C# or Rust for authority will not by itself improve artwork, GPU rendering or model understanding.

The pure domain library should consume state and validated commands and return outcomes/events. A host handles SQLite transactions, networking, model calls and platform files. Desktop and browser can share that domain behavior even when they use different hosts.

## Comparison

These are engineering judgments for this project, not measured speed rankings.

| Language | Main advantages here | Main costs | Assessment |
| --- | --- | --- | --- |
| TypeScript | Existing working engine; productive tagged command/state models; direct JavaScript ecosystem and browser core reuse | JS runtime/GC; types erased; native Godot needs a service or bridge; current Node/SQLite host is not browser code | Credible permanent choice, especially with Three.js/Babylon; lowest migration cost |
| C# | Strong general-purpose domain language; standalone .NET libraries; official Godot integration; explicit numeric types and mature tooling | Rewrite and save compatibility work; managed GC; Godot 4 C# cannot export to web | Preferred balance for a new desktop/Godot core with an online demo |
| Rust | Native code, explicit ownership and no GC; strong compile-time memory/thread safety; native and Wasm core targets | Ownership/interop/build complexity; separate platform adapters; community Godot bindings and experimental web integration | Preferred when portable local execution and memory control justify added engineering |
| C++ | Official Godot GDExtension bindings; native control; direct integration with native libraries | Memory/lifetime discipline and platform build burden; greater maintenance responsibility | Appropriate for specific native subsystems; insufficient project evidence to favor it for all rules |
| Typed GDScript | Fast Godot iteration, scene/editor integration, shared Godot desktop/web presentation | Core remains tied to the Godot runtime, even if headless; less suitable for an independently hosted domain library | Good presentation/glue language; not my first choice for the independent authority |
| Go | Straightforward service-oriented architecture; useful if a standalone backend dominates | Another bridge to presentation; no demonstrated project benefit over TS or C# | Viable, outside the final shortlist |

Technical sources: [TypeScript type erasure](https://www.typescriptlang.org/docs/handbook/2/everyday-types.html), [Godot C# support](https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_basics.html), [Rust design](https://rust-lang.org/), [official Godot C++ bindings](https://docs.godotengine.org/en/stable/tutorials/scripting/cpp/about_godot_cpp.html), [typed GDScript](https://docs.godotengine.org/en/stable/tutorials/scripting/gdscript/static_typing.html), [Go FAQ](https://go.dev/doc/faq).

## The browser distinction that changes the recommendation

There are two different requirements:

1. **Browser presentation with a server running our engine.** The authority can be TS, C#, Rust or another server language. A small web demo does not force the authority into JavaScript. A GDScript Godot web client could call a C# host running the same domain library used locally on desktop. That needs a separate web-compatible composition: it is not a one-click web export of the desktop C# project. Hosting, authentication, visibility, operating costs and latency require their own work and authorization.
2. **Browser presentation and local browser simulation.** The core must run in the browser. TS has the simplest direct route. Rust can compile a portable core to Wasm, but filesystem, threads and platform services need adaptation. A separately integrated .NET Wasm core is possible; it does not remove Godot's C# export restriction.

The current Node SQLite service cannot be dropped into a browser in any of these scenarios. Offline simulation also does not imply offline generative AI.

Sources: [Godot web export](https://docs.godotengine.org/en/stable/tutorials/export/exporting_for_web.html), [Rust wasm32 target limitations](https://doc.rust-lang.org/rustc/platform-support/wasm32-unknown-unknown.html), [.NET WebAssembly tooling](https://learn.microsoft.com/en-us/aspnet/core/blazor/webassembly-build-tools-and-aot?view=aspnetcore-10.0). The godot-rust maintainers explicitly call their [web extension support experimental](https://godot-rust.github.io/book/toolchain/export-web.html); a portable Rust library and a Godot Rust web extension are different integration problems.

## Performance and correctness

Do not infer performance from language reputation alone. Our engine resolves commands and world changes; the graphics engine can animate independently. Language choice becomes more significant for large active simulations, navigation or generation workloads. We have not measured those representative workloads.

Node can use [worker threads for CPU-intensive JavaScript](https://nodejs.org/api/worker_threads.html); it is incorrect to dismiss TypeScript as incapable of parallel execution. C# still has [garbage collection](https://learn.microsoft.com/en-us/dotnet/standard/garbage-collection/fundamentals). Rust avoids a tracing GC but allocations, algorithms, locks and host calls still affect latency. None of these languages automatically guarantees deterministic gameplay.

Repository inspection identifies earlier concerns than a proven language ceiling:

- `packages/rules/engine.ts` clones the input state for command resolution.
- `apps/service/store.ts` repeatedly stores full state including the growing log. Changing languages preserves the storage-growth problem unless we redesign it.
- `packages/worldgen/index.ts` uses a particular unsigned 32-bit RNG. A port must reproduce overflow and the exact draw sequence.
- Save hashes use SHA-256 over `JSON.stringify` output. A different serializer can change bytes through ordering or number formatting even when the apparent state is equivalent.
- Fractional coordinates, request retry identity, interruption boundaries and branch reuse are behavioral compatibility requirements.

C# offers useful numeric and allocation controls, but those do not prove faster results for this code. Native AOT is an optional deployment tool with [trimming and dynamic-code limitations](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/), not a prerequisite or automatic Godot/web solution.

## A concrete adoption check

Before a production port, compare the existing TS baseline with one small C# candidate using synthetic temporary saves. Preserve the current prototype as the behavioral reference. Exercise identical seeds and command traces, including exact retry, rejected action, interruption, fractional movement and checkpoint branching. Require identical outcomes and a deliberate versioned archive compatibility strategy; do not overwrite owner saves to test conversion.

Measure command latency distributions, allocations/memory and save growth across increasing active scenes and campaign histories. Exclude model-network latency from CPU timings, while reporting end-to-end experience separately. Verify Windows/macOS packaging and one web-demo connection using a free scripted provider. Rust deserves an equivalent candidate only if local browser simulation or measured native-control requirements make it a serious finalist.

The user has settled ownership of the gameplay engine and desktop priority. Core language, renderer, hosted demo and paid costs remain unselected. Current implementation is still TypeScript/Node, Canvas/DOM and SQLite.
