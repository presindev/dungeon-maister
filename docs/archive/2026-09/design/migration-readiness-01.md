# Unity migration readiness

2026-09-12. Stack selected: independent C# core plus Unity. Owner accepted the Unity 6.3 LTS direction; exact patch is not pinned. This is preparation, not an implemented migration.

## Verified now

- Current implementation remains Node/TS, Canvas/DOM and SQLite.
- `npm run check` passed strict typing, browser syntax and all 55 tests. These include headless and mocked client checks, not Unity or real cross-platform visual validation.
- No Unity project or C# project was found in the repository. Unity/Unity Hub were absent from the standard `/Applications` locations checked; Unity and dotnet were not on PATH, and dotnet was absent from two common install locations. A custom installation elsewhere has not been ruled out.
- All project sources remain untracked in Git. Establish a source-control baseline before migration edits; these existing files are valuable work.
- No source conversion, Unity install or save migration has occurred. Owner saves were not touched by the readiness check. The existing tests use temporary stores.

## Preparation and implementation sequence

1. Establish a reviewed source-control baseline and a recoverable backup of existing saves. Use SQLite's backup facility or a stopped-service consistent backup, not a casual copy of a live WAL database. Do not delete or reset campaigns.
2. Install/locate Unity Hub, an exact maintained Unity 6.3 LTS patch and compatible build modules/toolchain. Configure URP 2D. Observe account/license requirements; paid services need separate approval.
3. Add a separate Unity project and plain C# domain project. Keep the prototype runnable until replacement parity is demonstrated. Keep engine-independent models separate from Unity scenes, frame timing and platform APIs; select a Unity-compatible .NET API target rather than assuming the latest standalone .NET runtime works inside Unity.
4. Capture synthetic reference fixtures from the TS implementation and port contracts, validation, RNG and one-room command resolution. Match unsigned overflow, draw sequence, fractional coordinates, stable request identity, interruptions and public visibility projection. Original experimental mechanics stay labeled as such.
5. Implement persistence behind a platform adapter. Define a versioned copy-import path for archives, preserving legacy hash verification, RNG, commands, branches and checkpoints. A different JSON serializer must not silently invalidate old hashes. Desktop SQLite and browser storage require separate integration; do not assume the current Node host ports directly.
6. Recreate one playable 2D scene, composer/draft behavior, movement, dialogue, inventory and save/reload. Assets remain independent from mechanics. Keep the scripted free DM for compatibility work.
7. Produce real desktop and browser builds early. Test Windows/Linux/macOS on actual target environments, browser cold launch/input/storage, and demo-to-full save transfer. Filter demo content at packaging time. Set budgets for loads, memory and frame/command latency against a recorded baseline.
8. Establish repeatable builds, runtime smoke tests, failure logs and controlled release/rollback procedures for AI-led maintenance. Replace the old default launcher only after parity and owner playtest.

Migration work can proceed while knowledge review is pending, but cannot turn experimental fixtures into approved D&D rules. Real model calls, hosted services and paid infrastructure remain separate authorization decisions.

## Assessment

Product/stack direction is ready. Toolchain, source-control baseline, C# skeleton, compatibility fixtures/importer and deployment pipeline are not yet prepared. Ready to begin migration setup, not ready to claim a turnkey conversion or working Unity release.
