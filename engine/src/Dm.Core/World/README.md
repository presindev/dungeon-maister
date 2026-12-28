# World generation and spatial services

Everything here is deterministic, headless C# with no engine dependency. A `LocationSpec` written by the Dungeon
Master (or by a test) goes in; a playable `LocationMap` comes out. The presentation layer only draws the map: tiles,
objects, zones, spawns and exits are the single source of truth for collision, sight, light and movement.

| Part | Files | Purpose |
|---|---|---|
| Catalog | `WorldCatalog.cs`, `/worldpack/catalog.json` | The closed vocabulary: location kinds, zone purposes, features, object kinds |
| Generator | `Gen/*` | `MapGenerator`, layouts per family, furnishing, `MapValidator`, `GenerationReport` |
| Spatial | `Spatial/*` | `Pathfinder`, `Sight`, `LightModel`, `AreaTemplates`, `MapDescriber`, `MapGrid` |
| Serialisation | `TilePacking.cs` | Compact JSON for `Tile[]` and `bool[] Explored` |
| Debug view | `MapAscii.cs` | `MapAscii.Render` text renders, used by tests and the gallery below |

## Quick start

```csharp
var catalog = WorldCatalog.LoadDefault();            // DM_WORLDPACK, or the nearest worldpack/catalog.json above the binary
var spec = new LocationSpec { Id = "old_crypt", Name = "The Old Crypt", Kind = "crypt", Size = "medium",
    Features = { "chasm" },
    Zones = {
        new ZoneSpec { Id = "gate", Kind = "entrance" },
        new ZoneSpec { Id = "tomb", Kind = "boss_chamber", Occupants = { "lich" }, Tags = { "locked" } } },
    Exits = { new ExitSpec { Id = "up", Kind = "stairs_up", Side = "s", ToLocationId = "graveyard" } } };

LocationMap map = MapGenerator.Generate(spec, rng, catalog, out GenerationReport report);
Console.WriteLine(MapAscii.Render(map, zones: true));
```

## Catalog (`WorldCatalog`)

`worldpack/catalog.json` currently defines 18 location kinds, 46 zone purposes, 38 features and 189 object kinds.

- `WorldCatalog.LoadDefault()`, `Load(path)`, `FromJson(json)` — loading validates and throws `InvalidDataException`
  listing every problem (unknown family, zone purpose, prop, placement rule, missing required object kinds).
- `FindLocationKind / FindZonePurpose / FindObjectKind / FindFeature(key)` — lenient lookup (`NormaliseKey`: case, spaces, dashes).
- `CreateObject(kind, id, pos, rot)` — a `MapObject` filled in from the catalog (name, description, footprint, blocking, cover, light, verbs, tags).
- `DescribeForPrompt()` — the compact vocabulary text given to the DM model, so it only asks for things that exist.
- `WorldCatalog.Families` (`rooms`, `cave`, `wilderness`, `village`, `interior`, `ruin`) and `WorldCatalog.PlacementRules`.

## Generator (`Dm.Core.World.Gen`)

```csharp
LocationMap MapGenerator.Generate(LocationSpec spec, Rng rng, WorldCatalog catalog);
LocationMap MapGenerator.Generate(LocationSpec spec, Rng rng, WorldCatalog catalog, out GenerationReport report);
LocationSpec MapGenerator.Sanitise(LocationSpec spec, WorldCatalog catalog, GenerationReport report, Rng? rng = null);
List<string> MapValidator.Validate(LocationMap map, LocationSpec? spec = null);   // empty list = valid
string MapValidator.Fingerprint(LocationMap map);                                 // structure only, ignores cosmetics
```

Guarantees:

- **Deterministic.** Exactly two `NextUInt` draws are taken from the caller's `Rng`; every attempt runs on its own
  sub-stream. Same spec + same seed gives a byte-identical serialised map. No `System.Random`, clock or libm trig.
- **Never throws on an odd spec** (only on a null `rng`/`catalog`). Unknown kinds, themes, features, zone kinds, props,
  exit kinds and sizes are dropped or defaulted and listed in `GenerationReport.DroppedKeys`/`Warnings`; nothing is invented.
  The input spec is not modified; `GenerationReport.EffectiveSpec` is what was actually built.
- **Every requested zone exists**, every occupant gets a reserved `SpawnPoint` (`ReservedFor`) on a free walkable cell
  inside its zone, every exit exists on its requested side (or inside its `ZoneId`), and the party gets four clustered
  spawn points beside the first exit.
- **Connected.** All walkable cells, spawns and exits are reachable from the party spawn. Zones tagged `locked` or
  `secret`/`hidden` are sealed behind a locked or hidden door on purpose and marked `behind_locked_door`; no other
  zone may end up behind one.
- **Validated and repaired.** Each attempt is checked by `MapValidator`; a failed attempt is retried on a new
  sub-stream (up to `MapGenerator.MaxAttempts` = 6), then a plain grid-of-rooms fallback is used
  (`report.UsedFallback`). Specs with more than 24 zones go straight to the fallback; hard caps are 64 zones, 12 exits.
- Zone tags with effect: `locked`, `secret`/`hidden`, `dark` (no lit lights), `lit`. Zones whose purpose is marked
  `far_from_entrance` (boss rooms, treasuries, lairs) are placed far from the arrival exit.

`GenerationReport`: `Warnings`, `DroppedKeys`, `Family`, `Attempts`, `UsedFallback`, `RejectedAttempts`,
`RemainingIssues`, `EffectiveSpec`, `Ok`.

Conventions for object rotation: `Rot` 0 faces south (its back to a wall on the north), 1 west, 2 north, 3 east;
odd rotations swap the `W`/`H` footprint. Doors are objects tagged `door` with flags `open`, `locked`, `hidden`.

## Spatial services (`Dm.Core.World.Spatial`)

| API | Notes |
|---|---|
| `MapGrid.Build(map)` | Snapshot of walkability, doors and sight blockers; rebuild after the map changes |
| `Pathfinder.FindPath / FindPathAdjacent / FindPathWithin / ReachableCells / CanEnter / CanStep` | 8-way, 5 ft per cell, difficult terrain doubles; a diagonal needs both flanking cells free; `PathOptions` (`Occupied`, `MaxCostFeet`, `ThroughClosedDoors`, `ThroughLockedDoors`, `AllowDeepWater`); `PathResult` excludes the start cell, includes the destination, `TrimToBudget` |
| `Sight.HasLineOfSight / HasLineOfEffect / CanSee / FieldOfView / CoverBetween / MarkExplored` | Cover by corner tracing: none, half, three-quarters, total; an object's `Cover` can raise it |
| `LightModel.LevelAt / ComputeAll / BaseLevelAt / IsLit / Sources` | `LightLevel` Dark, Dim, Bright from ambience plus lit objects and carried lights |
| `AreaTemplates.Sphere / Cylinder / Cube / Cone / Line / Emanation / Clip` | Cells whose centre lies in the shape |
| `MapDescriber.Describe(map, viewerPos, visibleCells, options?)` | Text for the DM model: zone, exits with compass bearing and distance, notable objects, light |

## Serialisation

`LocationMap.Tiles` serialises as one string `"t1:<count>:<base64>"` (seven byte planes, each raw or run-length
encoded) and `Explored` as `"b1:<count>:<base64>"` (bit-packed). Both converters also read plain JSON arrays.
A 52x40 village with about 260 objects is roughly 85 kB of JSON, most of it objects.

## Gallery

Renders from `MapAscii.Render`. `@` party spawn, `m` monster spawn, `E` exit, `+` door, `*` light source.

### Rooms and corridors (`dungeon`, also `crypt`, `temple`, `sewer`, `mine`) — small, seed 7

```text
#######################
#######################
##c.*+..+@@.###########
##..c#.##<@.###########
##'.c#'##@..+..########
##########+###.+.c'####
##########..####...####
##########..####*c.####
##########..######+####
######c.....######..###
##########..#######.###
##########+########+###
########.*.#####Oc*.###
#######.......#....m.##
#######.O.O.#.+.O..O.##
#######.....#.+......##
########..*#####O..*###
#######################
#######################
Legend: # wall / rock  . floor / ground  + door  < stairs up / ladder  * light source  O pillar / standing stone  c container  ' small prop  @ party spawn  m monster spawn
Zone zone_1 [entrance] "Entrance" at (9,2) 3x3
Zone zone_2 [hall] "Hall" at (7,12) 5x5
Zone zone_3 [storage] "Storage" at (2,2) 3x3
Zone zone_4 [guard_post] "Guard Post" at (16,5) 3x3
Zone zone_5 [boss_chamber] "Boss Chamber" at (15,12) 6x5
```

### Caves (`cave`) — small, seed 4

```text
#######################################
#######################################
######################.'.'.....cc'#####
####################........o'..m.'####
##################.............o....###
###########......'.........o...o.....##
##########........................m..##
##########'.m.....................o..##
##########.....o'..........#....o....##
#########................###.........##
###...###....o'o.m.......###...o.....##
##........o...............#..........##
##.................##...............###
##...............######.............###
##@............######...............###
##@@.&.......######................####
##.@........#####...........###...#####
E..........#####...........####.#.#####
###........#####........m...###m..#####
###........#####....'.............#####
####.......#####.......o.....o.....####
#####......#####..om...............####
######....#######...'..m..........#####
##################.....o..#############
###################.....###############
#######################################
#######################################
Legend: # wall / rock  . floor / ground  E exit  & statue / altar / idol  c container  o blocking prop  ' small prop  @ party spawn  m monster spawn
```

### Wilderness (`forest`, also `swamp`, `road`, `camp`) — small, seed 3, features `river`, `campfire`

```text
%###%%%%%%%%%%~~~~~~~~~~~W~#########%
####%%%%%%%%%~WWWWWWWWWWWW~%#######%%
%%%%%%%%%%%%T~W~~'~'~~~~~~#%..%#%%%%%
%%%'..T%%%%%%~W~.......'........."%%%
%%%...'TTT%%%~W~oo......oo.....T."%%%
%%%.T...TTT%%~W~..................%%%
%%%".....TT%%~W~......".........%.%%%
%%%"......TTT~W~.....,,....'*oo...%%%
%%%"...'..'T.~W~..""",".....oo'..%%%%
%%%".o....""'~W~."""","".......'%%T%%
%%%'o.'..."T%~W~'""'","""'....%.%..%%
%%%....'T"T%%~W~%'""","""T"T%'%.%.%%%
%%%.....T""%%~W~%"""","....T%.%.%"%%%
%%%"..".."T%%~W~%%T".,....TT%.%.."%%%
%%%""""""..%%~W~%%%T.,....TTT.%%'%%%%
%%%""""""..%%~W~%%%%.,..m...T.%%.%%%%
%%%""""""o.%%~W~%%%%.,.....o..%%.%%%%
%%%""""""...%~W~%%%%o,........%%"%%%%
%%%.'"""...T~WW~%%%T.,...o....TT""%%%
%@@,,,,,,,,,===,,,,,,,'.....'...""%%%
%@%%%."""o..'W~%%%%T.'..........""%%%
E@%%%T"""..T~W~%%%%TToo..'......."%%%
%%%%%T"""...~W~%%%%.T.....'..'..."%##
%%%%%T....'.'W~%%%%'...........o..%##
%%%%%..o.'".'W~T%%%.TT.............##
%%%%%%T..".'WW'.....%%%%%%%%%%%%%..%#
%%%%%%%%%%%~W~%%%%%%%%%%%%%%%%%%%%%%%
%%%%%%%%%%%~W~%%%%%%%%%%%%%%%%%%%%%%%
Legend: # wall / rock  % thicket  . floor / ground  , path / dirt  " tall grass  ~ shallow water  W deep water  = bridge  E exit  * light source  T tree  o blocking prop  ' small prop  @ party spawn  m monster spawn
```

### Village (`village`) — medium, seed 5

```text
%%%%%%%%%%%%%%%%%%%%%EE%%%%#######%%%%%%%%%%%%%%%%%%%%
%%%%%%%%%%%%%%%%%%%%%@@@%%%%######%%%%%%%%%%%%%%%%%%%%
%%%%%%%%%%%....%%%...@::..T.TTT%%%%%%%%%...%%%%%%%%%%%
%%%.........##-#####..::..".T."""".'.....T.T""c"...%%%
%%%.""......#......+,,,::::::o"""".........TT"""...%%%
%%%"""......-oo'...#..:::::::.."""......TT.""""".o..%%
%%%"""....o.#c..o'.#.....""::..."".'......""""""...'%%
%%%"c.......#....'.#.....""::.......o....."|||||||||%%
%%%.........-......#.TT.."'::..'*.........T|,,,,,,,|%%
%%..........#......#.TTT.""::..............|,,,,,,o|%%
%%..........#..c*oo#..T..""::....T##-##-#T.|,,,,,,,|%%
%%..........##-##-##..T..""::.o...#*..oo#..|,,,o,,o|%%
%%.......................""::c....-.'...#..|o,,,,,,|%%
%%#....o................"""::c."""#..o.c#..|o,,,,,,|%%
%##.....""##-##-##.....T"""::.."""#..''.#..|,,,,cc,|%%
###"""'"""#..cc..#,,,,,,,,,,:m.."T-.....#..|'oo,,,,|%%
###"""""""#......+,.""""::::':::""#oo...#..|||||,|||%%
###*""""""#*o...o#,.""".:::::*:c"T#.....#..c...","""%%
###"""""""#*.....#,.""..::::::::"T##-#+##......T,"""%%
###"""""..-o..cc.#,.....:::::o::.TTT..,.........,"""%%
###""""...##-##-##,.....::::::::,,,,,,,,,,,,,,,,,.".%%
%%%"".............,.....:::::::'.........,'....m...###
%%%"............,,,....':c::::::...c.....,..c......###
%%%"............,......T:c::::::..##-####+#.Tc.....###
%%%........."""",....T.T:::::::'..#'''o'..#........###
%%%........"""..,...TT.TTTT.::T...-'o.....-....o....##
%%%........m....,...'..TT..T::...m#'''....#.........##
%%%.............,...""T.T.TT::....#.......#.........%%
%%..............,.T"""".....::....-.......#.........%%
%%..............,.##-######.::....#cc.....#.........%%
%%%.....T.......,.#.......#.::T...#o'.....#........%%%
%%"""...########,.-...&...-.::.'T'-o'.....#....".*.%%%
%%%"""..#o,,,,o#,.#..oo...#.::....#o.*...'#...."...%%%
%%%"""".-,,,,,,-,.#.......#.::T.""##-##-###...""...%%%
%%""T"".#c,,,,,#,.#...&&*.#.::.."""c"""""""...""....%%
%%""""".#c,,o,,+,.#.....*.+,,:.."""c""""o"""..""....%%
%%""""".-,,,,,,#..#...&...#.::.."""""""T""""..oc....##
%%%""""T#*ooo,,#..-.......-....."".T...TT""......'""##
%%%"""".##-##-##c.##-##-###"......................".##
%%""""%%%%%%%%%%%%%%TTTT."""".%%%%%%%%%###%%.....T.T##
%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%%###%%%%%%%%%%##
#%%%%%%%%%####%%%%%%%%%%%%%%%%%%%%#########%%%%%%%%%%%
Legend: # wall / rock  % thicket  . floor / ground  , path / dirt  : road / cobble  " tall grass  + door  - window  E exit  * light source  T tree  & statue / altar / idol  c container  | fence / palisade  o blocking prop  ' small prop  @ party spawn  m monster spawn
```

### Interior (`tavern`, also `interior`, `house`, `shop`, `manor`, `tower`) — medium, seed 2

```text
   #-##-##-###-##-##-###
   -ccc......#.........#
   #........'#.........-
   #........c#o.......*#
   -........c#o.'..c...#
   #c.*.....*#####+#####
   ##+####+###o'*......-
   #...#*...c#.''..c..@#
   -...#c....+'o'c''..@#E
   #...#..o..#'''ooo.@@+E
   #*..#....o###-##-####E
   -...#.....###
   #oo.#.....###
   #oo.#.....###
   #-###-##-####
Legend: # wall / rock  . floor / ground  + door  - window  E exit  * light source  c container  o blocking prop  ' small prop  @ party spawn
```

### Ruin (`ruin`) — small, seed 6

```text
%%%%%%%%%%%%%%%%%%%%%%%%%%%
%%%%%%%%%%%%%%%%;;;%%%%%%%%
%%"%%%%%%"%%%...;.#o.%%%%%%
%%";;####.......#.;;;;;##%%
%%"#....#########.#;..O&#%%
%%"#...&#..........#.m'.;%%
%%%;...'#.########.#....;%%
%%%#'m..#.##....##.+.O..#%%
%%%####.#.#......+.####+#%%
%%%####...#.*.o*.#;###..#%%
%%%####...#...o.'#..##.###%
%%%;........'.o..#..#....#%
%#;;.;;...##O...##..#.&&'#%
%#....###########...#.**.#%
%#....#............"#.&&.#%
%#...@###...&.O...."######%
%#*..@.@#%%%%..%%%%%%%%%%%%
%######@;%%%%%%%%%%%%%%%%%%
%%%%%%#E#%%%%%%%%%%%%%%%%%%
Legend: # wall / rock  % thicket  . floor / ground  " tall grass  ; difficult ground  + door  E exit  * light source  O pillar / standing stone  & statue / altar / idol  o blocking prop  ' small prop  @ party spawn  m monster spawn
```

## Adding content through the catalog only

No code change is needed for any of these; edit `worldpack/catalog.json` and run the tests (the validity sweep
picks up every location kind automatically).

**A new object kind** — add an entry under `object_kinds`:

```json
"weapon_rack": { "name": "weapon rack", "description": "A rack of spears and notched blades.",
  "w": 2, "h": 1, "blocks_move": true, "cover": "half",
  "verbs": ["search", "take", "examine"], "tags": ["furniture", "wood"], "place": "against_wall" }
```

Optional fields: `blocks_sight`, `light_radius` + `light_color` + `lit`, `container` + `loot_table`. Tags the
generator understands: `wall_mounted` (hangs on a floor cell beside a wall, shares the cell), `in_wall` (sits in
the wall line, like a window), `floor_cover` (rug-like, shares the cell), `door`, `tree`, `trap`. To make it
appear, list it in a zone purpose's `props` (`{"kind", "min", "max", "place"}`) or a location kind's `scatter`
(`{"kind", "per_1000"}`). Placement rules: `against_wall`, `center`, `corner`, `scattered`, `near:<kind>`, `ring`,
`rows`, `symmetric`, `on_wall`, `in_wall`, `doorway`.

**A new zone purpose** — add an entry under `zone_purposes` (`description`, `floor`, `min_size`, `max_size`,
`shapes`, `props`, optional `far_from_entrance`, `spawn_tag`, `ambient_spawns`, `door`, `setting`) and list its key in
the `zone_purposes` of each location kind that may use it.

**A new location kind** — add an entry under `location_kinds` choosing one of the six existing `family` layouts:

```json
"barrow": { "description": "A cramped burial mound.", "family": "rooms", "theme": "barrow_stone",
  "themes": ["barrow_stone"], "outdoors": false, "base_light": "dark", "sound_bed": "crypt", "fog": 0.1,
  "floor": "dirt", "zone_purposes": ["entrance", "crypt", "treasury", "room"],
  "filler_zones": ["crypt", "room"], "default_zones": ["entrance", "crypt", "treasury"],
  "exit_kind": "stairs_up", "features": ["bones", "webs", "collapsed_section"],
  "scatter": [{ "kind": "bones", "per_1000": 12 }] }
```

A new **family** (a new layout algorithm) or a new **feature** with its own terrain does need code in `Gen/`.
