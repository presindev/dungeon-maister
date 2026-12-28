# Art reference study — 2026-09-11

The owner rejected the latest in-game art as still ugly and asked us to examine Castle Crashers, Stardew Valley, Owlboy and Spirittea. This supersedes any implication that the September 11 detail pass met the desired quality. The Moonwater SVG remains an unapproved proposal; it is not evidence of a successful art direction.

## Images actually inspected

Downloaded the first publisher-supplied Steam gallery image for each game through the Steam appdetails endpoint and visually inspected the resulting images. Castle Crashers' first gallery image is title/menu artwork, not gameplay; the other three are gameplay scenes. Observations below are our visual analysis of those specific images, not a claim to have comprehensively reviewed animation or all environments. Temporary reference downloads are not shipped as game assets.

| Reference and source | Observed design | Application to Dungeon mAIster |
| --- | --- | --- |
| [Castle Crashers](https://store.steampowered.com/app/204360/Castle_Crashers/) · [inspected image](https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/204360/ss_a800d5bc5b31d84fb940c7d0449f1aea05ac3e0e.1920x1080.jpg) | Strong dark outlines, very large expressive heads, bold flat colors, varied exaggerated poses. Smooth drawn shapes rather than the other references' pixel treatment. | Character personality and readable silhouettes; do not mix its literal outlines with a mismatched soft sprite environment. |
| [Stardew Valley](https://www.stardewvalley.net/media/) · [inspected image](https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/413150/ss_b887651a93b0525739049eb4194f633de2df75be.1920x1080.jpg) | Warm ochre ground, saturated greens, clearly shaded wood/roof/stone, full building facades, distinctive props and crops. Characters are small relative to buildings. Repeating ground does not dominate scene composition. | Closest reference for readable overhead scale, material separation and an inhabited place. Quiet paths with authored clusters of detail at their edges. |
| [Owlboy](https://www.owlboygame.com/) · [inspected image](https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/115800/ss_9001e3af19a32a48e2b948d5050f626b3240c587.1920x1080.jpg) | Sculpted cliff silhouettes, lush irregular foliage, bright sky, layered clouds, colored rock shadows and a strong environmental focal point. Speech bubble anchored to the character. | Reference for composition, foliage clusters, color in shadows and handcrafted landmarks. Side-view geometry is not a drop-in overhead/isometric map. |
| [Spirittea](https://store.steampowered.com/app/1931010/Spirittea/) · [inspected image](https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/1931010/ss_91bfa379389ebb84cfd4f50b17e233d88494bf57.1920x1080.jpg) | Dense but ordered storefronts, signs, lamps, benches, roofs and vegetation; restrained earthy palette with red accents; slender readable people. Water and bank create a continuous landscape boundary. | Give the shrine signs of purpose and history: river engineering, offerings, aged structures and personal belongings. Use coherent structures spanning tiles rather than isolated square blocks. |

## Diagnosis of the current art

The current renderer exposes the collision grid as large alternating floor squares. Walls read as disconnected boxes; the bell reads as a diagram. Characters largely share one squat rectangular rig and portraits merely enlarge it. Brown/grey surfaces and uniform dark overlays compress the visual hierarchy. A few cracks, trim lines and moss strokes do not solve proportion, silhouette, composition or material design. The earlier vector concept also did not demonstrate the actual playable environment at game scale.

## Proposed replacement brief — not yet owner-selected

Use a coherent overhead pixel-art scene as the initial candidate: Stardew/Spirittea for readability and scale, Owlboy for environmental richness, Castle Crashers for expressive shape language. Preserve the medieval fantasy setting and original characters. Do not literally combine four rendering styles.

Produce one complete representative shrine view first, with a hero, Iona, keeper, bell structure, riverbank, bridge, walls and foliage. Keep the existing collision coordinates during that study. Make the bell structure an authored landmark; group stonework into continuous architectural forms; differentiate water, stone, wood, metal and cloth with deliberate color ramps. Give each person a distinctive shape as well as a palette. Create portrait illustrations separately from map sprites.

Proposed working scale: roughly 24–32 pixels tall for ordinary map characters, with scene objects proportioned around them; choose an exact grid and consistent nearest-neighbor scaling after judging a real-size scene. This is a proposal, not a new fixed asset contract. Decorative detail must not imply traversable height or a usable prop absent from state.

Acceptance before replacing the game art: inspect the full scene at actual play size and at reduced size; identify all four characters by silhouette; recognize materials without labels; distinguish the traversable path and focal objects; compare against the references side by side. Then test fog, hover and dialogue with those assets. Headless draw-call tests cannot approve appearance.

No additional renderer patch, paid image call, combat change or save modification was made during this reference study. Further art implementation should follow this replacement brief and visual evidence, not another superficial procedural-detail pass. Isometric/elevation work remains exploratory as recorded in direction-02.md.

## Owner authorization and first implementation

The owner subsequently said “go with it.” The first replacement is now integrated in `apps/game/art.js` and the party/dialogue portraits. See [scene](art-preview/shrine.png), [vision](art-preview/vision.png) and [portraits](art-preview/portraits.png). These are actual native Canvas renderer captures from synthetic state. The first render exposed overly dominant paving; its outline contrast and repetition were reduced before the final capture. This is an implemented candidate for owner visual review, not proof of matching the reference art quality. No combat, geometry or sight rules changed. All 53 checks passed; browser layout is not visually verified.
