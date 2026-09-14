# Windows SQLite runtime

`x86_64/sqlite3.dll` is the official SQLite 3.53.4 Windows x64 build.

- Source: https://www.sqlite.org/2026/sqlite-dll-win-x64-3530400.zip
- Published archive SHA3-256: `deddee963c810d1eeac3ce5e15c7c41da21a1c54d7a39cf54fbf577d2f50de3a`
- Extracted DLL SHA256: `ab57d0437795ecc757cb693f32ea224173fa9856594d95cfa6b5033e645cd1ec`
- Official metadata: https://www.sqlite.org/download.html
- SQLite licensing: https://www.sqlite.org/copyright.html (public domain)

The archive hash was verified before extraction on 2026-09-14. BuildGame restricts this native plugin to StandaloneWindows64/x86_64 and disables Editor/other-platform import. Unity-generated importer metadata is retained with the source.

Update deliberately: obtain the official archive and published hash, verify before extraction, record both hashes here, run persistence regressions and actual Windows runtime checks. Never treat a successful cross-build as proof that native save loading works on Windows.

macOS uses system SQLite. Linux uses the runtime soname `libsqlite3.so.0` (the system SQLite runtime must be installed); it does not require a development-package symlink. No Linux SQLite binary is bundled yet.
