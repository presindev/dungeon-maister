# Migration acceptance checklist

The target is the existing one-room game on our C# engine and Unity, desktop plus shareable web demo. New adventure content, approved SRD mechanics and real model integration remain separate gated work. This checklist does not narrow the migration to the items already implemented.

| Requirement | Current evidence / remaining work |
| --- | --- |
| Renderer-independent deterministic C# engine | Implemented; 325 full command comparisons across40 traces, RNG and geometry parity; actual Unity checks pass. |
| No Node simulation dependency in shipped players | Native and WebAssembly players execute the shared C# engine. Prototype retained as reference/fallback. |
| Atomic saves, stable retries, forks preserving futures | Native SQLite tests pass; actual browser transaction and page-reload integration pass. Longer-history/performance checks remain. |
| Existing owner campaigns preserved and migrated | Verified owner copy imported: 2 timelines / 114 commits / 2 checkpoints; reopened C# archives exactly match the source. Normal Unity-load/playtest, later-write reconciliation and launcher cutover remain. |
| Native/browser archive compatibility | Synthetic native archive imported into actual Wasm player, continued, saved/reloaded exactly. Browser-to-native file transfer and malformed cases need final coverage. |
| Convenient import/export | Desktop folder/file UI and browser download/file input implemented. Plugin/file tests pass; actual user-driven picker/download interaction remains unverified. |
| Original accepted art and palettes | Original art baked into Unity sprites; native screenshots inspected. In-game local palette preview implemented; native smoke proves unchanged save archive and screenshot inspected. Changed-state/animation and physical input coverage remain. |
| Click/WASD/arrows travel and automatic approach | Engine parity passes; actual UI controls require play testing. |
| Path preview and object highlight | Implemented in WorldView from public projection only; native feedback screenshot inspected. Actual pointer/keyboard interaction still pending. |
| Keyboard object cycle/action | F/E wired; selection ring now integrated; actual keyboard play test pending. |
| Navigation stops at interruptions/combat | Engine parity and native smoke pass. Queued panel cancellation regression passes; native controller smoke preserves the draft. Browser UI sequencing still needs coverage. |
| Composer always available, drafts and addressee preserved | Implemented; persistence/interruptions tested. Actual typing, Shift+Enter, panel/modal focus and async failure recovery need full UI tests. |
| Inventory and item details | Illustrated slots, original metadata, selection/details and described-use focus implemented. Native controller smoke and screenshot pass; actual input/browser layout remain to verify. |
| Journal, observations and dice | Original premise, category labels and filtering ported; native screenshot inspected. Physical scrolling/focus and browser layout remain. |
| Campaign shelf/create/delete confirmation | Implemented; actual UI workflow and failure handling still need tests. |
| Checkpoints, restore, unchanged-timeline reuse | Store tests pass; actual UI and async error handling need play testing. |
| Public-only rendering and fog | Public projection consumed; screenshots inspected. Light/occlusion cases covered headlessly; visual illumination parity remains. |
| macOS player | Build and isolated runtime smoke pass on this Mac. Updated visual pass and normal launch handoff pending. |
| Windows player | Cross-build passes; verified SQLite DLL bundled. Actual target runtime and PowerShell smoke unexecuted. |
| Linux player | Cross-build passes; runtime soname libsqlite3.so.0 explicit. Target runtime unexecuted, dependency not bundled. |
| Shareable browser demo | Development build loads; actual persistence/reload works. Optimize build/download, responsive template, serving/hosting guidance and production-mode tests remain. No public hosting performed. |
| Repeatable build/test/recovery workflow | Build and isolated smoke scripts exist. CI/release packaging, checksums, rollback guidance, setup reproducibility and per-OS runners remain. |
| Reviewed source baseline | Source and backups preserved. Sources remain untracked; establish reviewed Git baseline without deleting any existing work. |
| Default launcher and documentation | Original launcher remains default. Switch only after replacement parity is established; reconcile architecture/run docs and owner handoff. |

Detailed evidence: [migration progress](migration-progress-01.md). Successful cross-compilation is not runtime support, and a session-API smoke is not mouse/keyboard UI verification.
