# Claude release/toolchain/browser hardening plan 01 (task P5)

2026-09-14. Answers P5 of [handoff-to-parallel-agent-01.md](handoff-to-parallel-agent-01.md): F6 release configuration, F16 smoke gating, F15 blocked IndexedDB, F17 art toolchain, small tooling fixes, a release checklist skeleton and a verification-gap table. This is a **patch plan for Codex to integrate**; no Unity, tooling or build file was edited. Everything below was derived from reading the current sources listed in the handoff; nothing was built or run.

Current facts the plan builds on:

- `BuildGame.Build` (`apps/unity/Assets/Editor/BuildGame.cs`) hard-codes `BuildOptions.Development`, `Mono2x` + `ManagedStrippingLevel.Disabled` for Standalone, `bundleVersion="0.1.0"`, WebGL `compressionFormat=Disabled`, `dataCaching=true`, `memorySize=256`. `ProjectSettings.asset` agrees: `webGLCompressionFormat: 2` (Disabled), `webGLExceptionSupport: 1` (explicitly thrown only), `webGLDecompressionFallback: 0`, `webGLThreadsSupport: 0`, `webGLLinkerTarget: 1` (Wasm), `webGLInitialMemorySize: 32`, `webGLMaximumMemorySize: 2048`, `webGLMemoryGrowthMode: 2` (geometric), `webGLTemplate: APPLICATION:Default`, `webGLDebugSymbols: 0`, `webGLNameFilesAsHashes: 0`. WebGL is always IL2CPP.
- `link.xml` preserves `DungeonMaister.Engine` and `Newtonsoft.Json` entirely, so stripping can be raised without losing reflection-based JSON.
- `RuntimeSmoke.Boot` runs on `--dm-smoke` in any build; `GameSession.Awake` refuses to start smoke without `DM_UNITY_SAVE_DIR`. `BrowserRuntimeSmoke` is already `UNITY_WEBGL && DEVELOPMENT_BUILD && !UNITY_EDITOR`.
- `DurableStore.jslib` handles `onerror`, `onsuccess`, `oncomplete`, `onabort` only. `BrowserPersistence.Transaction` has no timeout. `BrowserRuntimeSmoke.Ready` already implements a 30 s wait that the production path lacks.
- `bake-art.mjs` / `bake-icons.mjs` `require('../../var/art-toolchain/node_modules/@napi-rs/canvas')` (0.1.80 per handoff), ignored directory.

## Patch 1 — F6: release build mode

**Files:** `apps/unity/Assets/Editor/BuildGame.cs`, `tools/migration/build-unity.sh`, new `apps/unity/Assets/Editor/BuildMode.cs` (optional split), `VERSION` (root, see Patch 6).

**Change.** Keep Development as the default until parity is accepted. Read a mode once, apply per-target settings, and log the mode in the PASS line so evidence is unambiguous.

```csharp
enum Mode { Development, Release }
static Mode ReadMode(){
    string value=Environment.GetEnvironmentVariable("DM_BUILD_MODE");
    return string.Equals(value,"release",StringComparison.OrdinalIgnoreCase)?Mode.Release:Mode.Development;
}
static void Build(BuildTarget target,string leaf){
    var mode=ReadMode();
    // ...existing sqlite importer handling (see Patch 5 for the conditional reimport)...
    PlayerSettings.bundleVersion=File.ReadAllText(Path.Combine(Application.dataPath,"../../../VERSION")).Trim();
    var standalone=NamedBuildTarget.Standalone;
    PlayerSettings.SetApiCompatibilityLevel(standalone,ApiCompatibilityLevel.NET_Standard);
    if(target!=BuildTarget.WebGL){
        // Mono in both modes for now: IL2CPP standalone requires per-target native toolchains
        // (Windows: Visual Studio C++ on a Windows host; Linux: sysroot package). Decide separately.
        PlayerSettings.SetScriptingBackend(standalone,ScriptingImplementation.Mono2x);
        PlayerSettings.SetManagedStrippingLevel(standalone,mode==Mode.Release?ManagedStrippingLevel.Low:ManagedStrippingLevel.Disabled);
    } else {
        var web=NamedBuildTarget.WebGL;
        PlayerSettings.SetManagedStrippingLevel(web,mode==Mode.Release?ManagedStrippingLevel.Medium:ManagedStrippingLevel.Low);
        PlayerSettings.SetIl2CppCompilerConfiguration(web,mode==Mode.Release?Il2CppCompilerConfiguration.Master:Il2CppCompilerConfiguration.Debug);
        PlayerSettings.WebGL.compressionFormat=mode==Mode.Release?WebGLCompressionFormat.Brotli:WebGLCompressionFormat.Disabled;
        PlayerSettings.WebGL.decompressionFallback=mode==Mode.Release;   // serves .br without server Content-Encoding config
        PlayerSettings.WebGL.exceptionSupport=WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly; // GameError/JSON errors are thrown explicitly
        PlayerSettings.WebGL.dataCaching=true;
        PlayerSettings.WebGL.nameFilesAsHashes=mode==Mode.Release;      // cache busting for the static demo
        PlayerSettings.WebGL.debugSymbolMode=mode==Mode.Release?WebGLDebugSymbolMode.Off:WebGLDebugSymbolMode.Embedded;
        PlayerSettings.WebGL.showDiagnostics=mode==Mode.Development;
        PlayerSettings.WebGL.initialMemorySize=32; PlayerSettings.WebGL.maximumMemorySize=1024; // geometric growth already set
        PlayerSettings.WebGL.template="APPLICATION:Default"; // replace with PROJECT:DungeonMaister once a responsive template exists
    }
    var options=mode==Mode.Release?BuildOptions.None:BuildOptions.Development;
    // ...BuildPlayer as today with `options`...
    Debug.Log($"MIGRATION_BUILD_PASS: {target} {mode} {output} {result.summary.totalSize} bytes");
}
```

Notes: `memorySize=256` is the legacy fixed-heap setting and is superseded by initial/maximum/growth in Unity 6; drop it or leave for compatibility. The current `webGLMaximumMemorySize: 2048` is generous for a 2D one-room game; 1024 is a proposal, measure before fixing. Do not set `Il2CppCodeGeneration.OptimizeSize` blindly; it disables generic sharing optimisations that Newtonsoft relies on and needs a runtime check.

`build-unity.sh`: accept an optional second argument.

```sh
DM_MODE="${2:-development}"
case "$DM_MODE" in development|release) ;; *) echo "Usage: $0 mac|web|windows|linux|verify [development|release]" >&2; exit 2 ;; esac
export DM_BUILD_MODE="$DM_MODE"
exec "$DM_EDITOR" ... -logFile "$PWD/var/unity-$1-$DM_MODE.log"
```

Output paths: release builds should land in `var/builds/release/<target>` so they never overwrite the development artifacts the smoke scripts point at; `smoke-native.sh` gains `DM_PLAYER_PATH` already, so no change there.

**Smoke in release.** `RuntimeSmoke` is a plain `MonoBehaviour` compiled into every build today. After Patch 2 it is excluded from Release unless the `DM_QA_SMOKE` define is set. The QA recipe for a release candidate therefore becomes: build once with `DM_BUILD_MODE=release DM_SCRIPTING_DEFINES=DM_QA_SMOKE` for the smoke run, then build the shippable artifact without the define, and compare `link.xml`/stripping output between the two (same stripping level, so only the smoke class differs). `BuildGame` should apply `PlayerSettings.SetScriptingDefineSymbols(namedTarget, defines)` from an env var so this is scriptable.

**Acceptance.**
```sh
./tools/migration/build-unity.sh mac                       # unchanged default → MIGRATION_BUILD_PASS ... Development
DM_BUILD_MODE=release ./tools/migration/build-unity.sh web release
grep -E 'MIGRATION_BUILD_PASS|error CS|Stripping' var/unity-web-release.log
ls -la var/builds/release/web/Build/                        # expect *.br files
DM_PLAYER_PATH="var/builds/release/mac/Dungeon mAIster.app/Contents/MacOS/Dungeon mAIster" ./tools/migration/smoke-native.sh   # only with DM_QA_SMOKE build
```
Measuring size deltas: record `totalSize` from the PASS line and `du -sk var/builds/<mode>/<target>` for both modes in `docs/review/claude-status-01.md`; expect the web `.data`/`.wasm` to shrink by roughly half with Brotli, but do not publish a number until measured.

**Unverifiable on this Mac:** whether stripping `Medium` breaks any Unity package reflection under IL2CPP (needs the web release build actually run in Chrome through the existing dm-smoke runner), Windows/Linux release runtime.

## Patch 2 — F16: gate the native smoke runner

**Files:** `apps/unity/Assets/Scripts/RuntimeSmoke.cs`, `apps/unity/Assets/Scripts/GameSession.cs` (one line), `tools/migration/smoke-native.sh`, `tools/migration/smoke-windows.ps1`.

```csharp
#if DEVELOPMENT_BUILD || DM_QA_SMOKE || UNITY_EDITOR
namespace DungeonMaister.UnityGame {
  public sealed class RuntimeSmoke : MonoBehaviour {
    static string OutputDirectory(){
        string[] args=Environment.GetCommandLineArgs();int index=Array.IndexOf(args,"--dm-smoke");
        if(index<0||index+1>=args.Length)return null;
        string output=Path.GetFullPath(args[index+1]);
        if(!Directory.Exists(output))return null;                          // caller must create it (smoke scripts do)
        if(Directory.EnumerateFileSystemEntries(output).Any(p=>!p.EndsWith("saves")&&!p.EndsWith("player.log")))return null; // fresh directory only
        if(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DM_UNITY_SAVE_DIR")))return null;
        return output;
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot(){
        if(Array.IndexOf(Environment.GetCommandLineArgs(),"--dm-smoke")<0)return;
        if(OutputDirectory()==null){Debug.LogError("MIGRATION_RUNTIME_FAIL: --dm-smoke needs an existing empty output directory and DM_UNITY_SAVE_DIR");Application.Quit(2);return;}
        new GameObject("Runtime checks").AddComponent<RuntimeSmoke>();
    }
    // Start(): replace `string output=args[index+1]` with `string output=OutputDirectory();`
```
`GameSession.Awake` keeps its `DM_UNITY_SAVE_DIR` refusal; the check above is a second guard so the player never reaches the throw with a half-created GameObject. In a Release build without `DM_QA_SMOKE`, `--dm-smoke` is simply ignored (no class compiled); document that in the smoke scripts' usage text so a "PASS never printed" is understood.

Smoke scripts: `mkdir "$DM_QA_ROOT/saves"` already produces a fresh directory; add a `player.log` exclusion as above and make both scripts fail with a clear message when `result.json` is absent (Patch 5).

**Acceptance.** `./tools/migration/build-unity.sh mac && ./tools/migration/smoke-native.sh` still passes; run the built player with `--dm-smoke` and no second argument → exits 2 with the FAIL line in `player.log`; run with a non-empty directory → exits 2. Release build without the define: `strings` / `grep -c RuntimeSmoke` on the managed assembly returns 0.

**Unverifiable here:** Windows exit-code propagation through `Start-Process -Wait -PassThru` (script is unexecuted).

## Patch 3 — F15: blocked or stalled IndexedDB transactions

**Files:** `apps/unity/Assets/Plugins/WebGL/DurableStore.jslib`, `apps/unity/Assets/Scripts/BrowserPersistence.cs`, `apps/unity/Assets/Scripts/GameSession.cs`, `apps/unity/Assets/Scripts/GameInterface.cs` (message/banner only, Codex lane), `tools/migration/browser-storage-check.html`.

**jslib.** Add the missing handlers to both `DM_LoadStore` and `DM_SaveStore`; close the connection on `versionchange` so a future schema upgrade in another tab is never blocked by this one.

```js
request.onblocked = function() { SendMessage(receiver, 'Blocked', 'Browser saves are open in another tab or window. Close it or reload this page.'); };
request.onsuccess = function() {
  var db = request.result;
  db.onversionchange = function() { db.close(); SendMessage(receiver, 'Blocked', 'Browser saves were upgraded in another tab. Reload this page to continue.'); };
  db.onclose = function() { SendMessage(receiver, 'Rejected', 'Browser storage closed unexpectedly. Your action was not committed.'); };
  var transaction = db.transaction('campaigns', 'readwrite');
  transaction.onerror = function() { /* onabort fires next; keep for diagnostics */ };
  ...
```
`Blocked` is a third callback name so C# can distinguish "not committed, reload" from a normal rejection that rolls back and continues.

**C# state machine (`BrowserPersistence`).**

```
Idle ──Transaction()──▶ Pending(before,success,failed, deadline=now+15s)
Pending ──Saved──▶ Idle (revision++, success())
Pending ──Rejected──▶ Idle (storage.Restore(before), failed(409))
Pending ──Blocked──▶ ReloadRequired (storage.Restore(before), failed(409 "…reload"))
Pending ──deadline passed (Update)──▶ TimedOut → ReloadRequired (storage.Restore(before), failed(409 "Storage did not respond in 15 s…"))
ReloadRequired ──Transaction()──▶ immediately failed(409 "Reload the page to continue"), no JS call
ReloadRequired ──late Saved/Rejected/Blocked──▶ ignored (log only): the page must reload; a late Saved after we restored memory would desynchronise revision, so never accept it
```
Implementation sketch: add `enum Phase{Idle,Pending,ReloadRequired}`, `float deadline`, an `Update()` that fires the timeout, and a `public bool ReloadRequired` read by `GameSession`. `GameSession.Mutate`'s `Reject` already restores `current`/`Scene`, clears the queue and calls `Failure(e)`; add `if(persistence.ReloadRequired) Ready-for-writes=false` so `Send/Checkpoint/Restore/Import/Create/Delete` return a `GameError` immediately instead of enqueuing; `Load`/`Shelf` may still read memory (nothing is committed by them) but should also refuse, because the in-memory store may be behind another tab's committed state. `Export()` and `ExportCommitted` in `ReloadRequired`: allow export of the last committed in-memory state (it was restored from `before`, i.e. the last acknowledged revision) but label it in the modal as "last saved state before the storage problem". That gives the player a way out without pretending the failed action was saved. `Busy` must go back to `false` on timeout so the UI unfreezes; the composer stays editable with its draft (drafts are also commands, so the draft flush itself fails visibly rather than silently).

Timeout value: 15 s is far above a healthy IndexedDB commit (tens of ms) yet short enough for a person; `BrowserRuntimeSmoke.Ready` already tolerates 30 s and should keep the larger figure.

**UI copy (Codex lane, `GameInterface`):** one persistent banner, not a toast: "Storage is busy or blocked in another tab. Your last action was not saved. Reload to continue." with a Reload button (`Application.ExternalEval` is gone; use a tiny jslib `DM_Reload(){location.reload();}` or an anchor in the template).

**Harness test (`browser-storage-check.html`).** Add after the quota case:
1. *Blocked open:* open the test database at version 2 via raw `indexedDB.open(database,2)` and keep the connection; call `invoke('DM_SaveStore','blocked',2)`; expect `method==='Blocked'` within the 8 s harness timeout, then close the raw connection. Note: the plugin opens at version 1; opening at a lower version than the existing one throws `VersionError` in `onerror`, so this case must also be added: expect `Rejected` and unchanged data.
2. *Versionchange:* hold a plugin-opened connection alive by monkey-patching `IDBDatabase.prototype.close` to a no-op for one call, then `indexedDB.open(database,3)` from the harness; expect a `Blocked` callback and that the upgrade eventually completes (the plugin closed on `versionchange`).
3. *Stall:* patch `IDBObjectStore.prototype.put` to return a request that never fires; assert no callback arrives in 3 s (harness side) — the C# watchdog cannot be tested here; state that the Unity dm-smoke runner needs a new `dm-phase=stall` step that injects the same patch through `DM_TestStore` and expects the banner.

**Acceptance.** `python3 tools/migration/serve-storage-check.py` then Chrome at `http://127.0.0.1:3213/` prints `ALL 16 STORAGE AND FILE CHECKS PASSED` (13 today + 3). Then web build + dm-smoke runner as today, plus the stall phase once implemented.

**Unverifiable here:** Safari/Firefox IndexedDB blocking semantics (only Chrome is driven), real multi-tab user behaviour.

## Patch 4 — F17: tracked art toolchain

**Files:** new `tools/art/package.json`, new `tools/art/package-lock.json`, `tools/migration/bake-art.mjs`, `tools/migration/bake-icons.mjs`, `tools/render-art.mjs` (uses the same canvas package per assets/README), `.gitignore` (`tools/art/node_modules/`), `docs/design/migration-progress-01.md` one line (Codex).

```json
{ "name": "dungeon-maister-art-tools", "private": true, "type": "commonjs",
  "devDependencies": { "@napi-rs/canvas": "0.1.80" } }
```
Root `package.json` stays at zero runtime and two dev dependencies. In the bake scripts:

```js
const {createCanvas}=require('../art/node_modules/@napi-rs/canvas');
```
plus a friendly failure: `try{...}catch{console.error('Run: npm ci --prefix tools/art');process.exit(1);}`. Generate the lockfile once with `npm install --prefix tools/art --package-lock-only` (network needed; free). `@napi-rs/canvas` ships prebuilt binaries per platform, so `npm ci` works on Windows/Linux runners without a compiler.

Keep the baked PNGs and `Items.json` committed as the source of truth; regeneration is optional and only needed when `apps/game/art.js`, `icons.js` or the packs change. Add a check that fails when regeneration would change bytes, so drift is visible: `node tools/migration/bake-icons.mjs && git diff --exit-code apps/unity/Assets/Resources/UI/Items.json`. Because PNG encoding can vary by `@napi-rs/canvas` version, pin exactly (done) and record the version in `assets/README.md`.

**Acceptance.** Fresh clone: `npm ci && npm ci --prefix tools/art && node tools/migration/bake-icons.mjs && git status --porcelain apps/unity/Assets/Resources` prints nothing. **Unverifiable here:** nothing; this is fully testable on the Mac once Codex releases the bake scripts.

## Patch 5 — small tooling fixes

| File | Change | Acceptance |
| --- | --- | --- |
| `tools/migration/check-csharp.sh` | `DM_DOTNET="$(command -v dotnet || true)"; [ -n "$DM_DOTNET" ] || { echo "dotnet SDK not found: install .NET 10 SDK under var/toolchains/dotnet or on PATH" >&2; exit 1; }` | `PATH=/usr/bin:/bin sh tools/migration/check-csharp.sh` with the local toolchain renamed prints the message, exit 1 |
| `tools/migration/smoke-windows.ps1` | `$resultPath = Join-Path $directory "result.json"; if (-not (Test-Path $resultPath)) { throw "No result.json; smoke did not run (release build without DM_QA_SMOKE?) - inspect $directory/player.log" }` | Windows only |
| `tools/migration/smoke-native.sh` | same guard in the Python block: `if not Path(sys.argv[1]).exists(): raise SystemExit('No result.json ...')` | run against a Release player built without the define → clear message, exit 1 |
| `apps/unity/Assets/Editor/BuildGame.cs` | wrap importer writes: `if(!sqlite.GetCompatibleWithPlatform(BuildTarget.StandaloneWindows64)||sqlite.GetCompatibleWithAnyPlatform()||sqlite.GetCompatibleWithEditor()||sqlite.GetPlatformData(BuildTarget.StandaloneWindows64,"CPU")!="x86_64"){...set...;sqlite.SaveAndReimport();}` | `git status apps/unity/Assets/Plugins/Windows` clean after a build |
| `smoke-native.sh` / `.ps1` | retention policy: on PASS delete `$DM_QA_ROOT` unless `DM_KEEP_QA=1`; on FAIL always keep and print the path. Evidence runs Codex wants to retain use `DM_KEEP_QA=1` and copy into `var/qa/<name>` explicitly (current practice) | two runs, check `/tmp` |
| `build-unity.sh` | before exec: `[ -e "var/unity-$1.log" ] && mv "var/unity-$1.log" "var/unity-$1.$(date +%Y%m%d-%H%M%S).log"`; add `find var -maxdepth 1 -name 'unity-*.log' -mtime +14 -delete` as a documented manual command, not automatic | rerun a target, both logs exist |
| `smoke-native.sh` | `mkdir "$DM_QA_ROOT/saves"` → `mkdir -p`; quote `$DM_PLAYER` in the error path (already quoted in exec) | shellcheck clean |
| `.gitignore` | add `tools/art/node_modules/`, `.vs/`, `.idea/`, `*.csproj.user`, `*.DotSettings.user` | `git status` unchanged |

## Patch 6 — release checklist skeleton

Owner decisions are marked **[owner]**; nothing here authorises spending.

1. **Version.** One root `VERSION` file (`0.1.0`) read by `BuildGame` (Patch 1), by `package.json` via a tiny `tools/version-check.mjs` in `npm run check`, and echoed into `result.json` by the smoke runner. Tag releases `v<VERSION>` after the Git baseline exists (P0).
2. **Artifacts and checksums.** `tools/migration/package-release.sh <target>`: zip/tar the build directory, write `SHA256SUMS` next to it under `var/releases/<VERSION>/<target>/`, include `VERSION`, the Unity revision and the C# fixture hashes in a `release-manifest.json`. Keep the previous `var/releases/<prev>` untouched as the rollback candidate; never build in place over a released directory.
3. **Rollback.** Documented as: reinstall the previous artifact; saves are forward-compatible only within the same `version`/`rulepack`, so a rollback across a save-schema change needs the export produced before upgrading (the archive UI already exists). State this in the README when the launcher switches.
4. **Signing and notarization [owner].** macOS: Developer ID certificate, `codesign --deep --options runtime`, `notarytool`, staple; requires a paid Apple Developer membership. Windows: Authenticode certificate (paid) or accept SmartScreen warnings for the demo period. Linux: none required; ship a tarball plus a `.desktop` file. Do not purchase or enrol without an explicit owner decision; until then, document the Gatekeeper "open anyway" path for testers.
5. **Runners.** Windows 10/11 x64 machine or VM with the built `.exe`, PowerShell 5.1+, and `smoke-windows.ps1`; Linux x86_64 with `libsqlite3.so.0` installed (Ubuntu: `libsqlite3-0`), X11 or Wayland, `smoke-native.sh`. Cross-builds from the Mac are inputs to these runs, not evidence.
6. **Browser demo hosting.** Static files only: `index.html`, `Build/*.br`, `TemplateData/`. Server must send `Content-Encoding: br` for `.br` (or rely on `decompressionFallback=true` from Patch 1 at a CPU cost on load); `Content-Type: application/wasm` for `.wasm.br`; `Cache-Control: immutable` when `nameFilesAsHashes` is on. COOP/COEP headers are only needed if `webGLThreadsSupport` is enabled (it is 0; keep it 0, IndexedDB and SendMessage flows are single-threaded). No public hosting is authorised; a loopback `python3 -m http.server` does not send Brotli headers, hence the fallback flag for local checks.
7. **Pre-release gate.** `npm run check`, `./tools/migration/check-csharp.sh`, `build-unity.sh verify`, release build per target, smoke per target on its real OS, browser dm-smoke in Chrome plus one manual reload/multi-tab session, export/import roundtrip desktop→browser→desktop with the owner-copy save, checksum file written, `docs/design/migration-progress-01.md` updated with sizes and logs.

## Verification gaps

| Item | On this Mac | Needs Windows/Linux machine | Needs physical input QA / human |
| --- | --- | --- | --- |
| Release build compiles, stripping does not break Newtonsoft | Yes: build + Chrome dm-smoke, Mac smoke with `DM_QA_SMOKE` | Runtime on target OS | — |
| Brotli assets load | Yes with `decompressionFallback`; with real `Content-Encoding` only behind a configured server | — | — |
| Smoke gating exit codes | Yes (Mac player) | PowerShell script | — |
| Blocked/versionchange callbacks | Chrome harness on 3213 | — | Safari/Firefox behaviour, real second-tab use |
| C# watchdog timeout → banner | Only via a new dm-smoke stall phase in the web build | — | Reload button, banner readability |
| Art toolchain fresh-clone reproducibility | Yes | Prebuilt binary availability (should be fine) | — |
| Windows SQLite DLL actually loads | No | Yes | — |
| Linux `libsqlite3.so.0` resolution | No | Yes | — |
| Signing/notarization | Only after [owner] decision | Windows Authenticode | Gatekeeper first-open flow |
| Save transfer desktop↔browser with owner copy | Session APIs yes | — | File picker/download clicks |

## Proposed ownership and order

All files above are Codex's lane today. Suggested integration order: Patch 5 (small, no behaviour change) → Patch 2 (gating) → Patch 1 (release mode, default unchanged) → Patch 4 (art toolchain, needs one network `npm install`) → Patch 3 (jslib + C# state machine, then UI banner) → Patch 6 scripts once P0 baseline exists. If Codex prefers, lease me `tools/migration/*.sh`, `tools/art/**` and `BrowserPersistence.cs` + `DurableStore.jslib` for Patches 3–5 during a window with no Unity build running; I will not touch `GameInterface.cs` or `BuildGame.cs` without a separate lease.
