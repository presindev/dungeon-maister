# Original art kit

`apps/game/art.js` is the editable source for the code-native pixel art. No image model, stock imagery or external asset downloads were used. The two JSON packs are original palettes and versioned metadata authored for this repository.

The character rig is 32×32, foot pivot (16,28), hand attachment (24,19). Layers are body → outfit → hair → weapon. Appearance recipes persist semantic choices (`warm/deep`, `short/long`, `ranger/scholar/keeper`, `sword/staff/none`), not atlas coordinates. Four directions and idle, walk, attack, hit, interact and incapacitated poses are provided as simple procedural transforms. Walk uses a two-frame cadence; this is a feasibility proof, not a complete production animation kit. Reduced-motion preferences disable cycling.

`marsh-v1` (Moonwater) and `ember-v1` (Autumn ember) share the contract. The in-game Art button previews the other pack without changing state or save hashes. New campaigns may pin either pack. This proves palette/metadata replacement; a fully different artist-authored rig or atlas is not yet tested.

Artist handoff: replace primitives with aligned layers or atlas-backed semantic IDs; preserve pivots and attachments or version the adapter. Collision, HP, location, targeting and outcomes must stay in the engine. Introduce an asset digest registry and migration tests before replacing the pinned v1 source in a distributed release.

`apps/game/icons.js` contains original SVG line drawings for the inventory and contextual actions. These are local code-native assets, not generated bitmaps or copied game/mod art. Hover highlighting is a renderer effect; it never changes targeting legality. Torch positions now come from `packages/scene/geometry.js` and drive authoritative illumination independently of the selected art palette.

The September 11 detail pass adds trim, hair highlights, a keeper crown, moss and chipped paving. [Moonwater concept sheet](concepts/moonwater-01.svg) proposes more expressive original character portraits for the human artist; it is a separate vector study, not the current sprite rig or an approved final art direction.

## Reference-led replacement — September 11

The owner approved the direction in `docs/design/art-reference-study-01.md`. The renderer now uses original polygon/sprite artwork, a mossy flagstone court, connected perimeter masonry, fluted columns, timber crossings and a roofed bronze bell. It preserves the existing map and semantic appearance fields. Palette manifests and save data were not rewritten. The renderer derives its revised colors from the pack identity; extending this revised palette into a versioned manifest is a future asset-contract task.

Map characters distinguish the scarfed adventurer, long-haired Iona, Tamsin's broad hat and the keeper's reed crown. `drawPortrait` renders separate illustrated busts for party and dialogue UI; they no longer enlarge map sprites. This replaces the old primitive rendering description above; it is still an original code-native art system rather than a finished artist-authored atlas. It does not claim parity with the reference games.

[Full scene](../docs/design/art-preview/shrine.png) · [Projected vision](../docs/design/art-preview/vision.png) · [Portraits](../docs/design/art-preview/portraits.png).

These PNGs are actual renderer output from synthetic seed-0 state, using a temporary installation of `@napi-rs/canvas` outside the repository. They are not browser screenshots or player-save captures. `tools/render-art.mjs` reproduces them; set `DM_ART_CANVAS_MODULE` to the installed package's absolute path, then run `node tools/render-art.mjs /tmp/dm-art-preview`. This optional QA utility adds no game runtime dependency. The default suite remains dependency-free at runtime.

`drawMenuScene` supplies a campaign-independent title-screen illustration with the same original sprites and material colors. [Menu illustration preview](../docs/design/art-preview/menu.png) is native Canvas output, not a browser-layout screenshot. Main-menu CSS supplies squared borders, parchment/moss panels and brass actions; the creation dialog shares that theme.
