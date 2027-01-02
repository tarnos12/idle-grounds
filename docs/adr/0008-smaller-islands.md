# ADR 0008 - Smaller Islands: 61 x 61 instead of 93 x 93

Status: built (2027-01-02, `bg/size2b`), except one load of a copy of the owner's save. Changes the Island size in ADR 0003 and ADR 0007 section 2.
Owner (2027-01-02): "reduce island sizes, they are too big from what I Could tell."
Pictures: `docs/Design/feedback/island-size-93-vs-61-map.png`, `docs/Design/feedback/island-size-93-vs-61-zoom.png`
(schematics drawn from simulation results, not game screenshots).

## Decision

**All 11 Islands get a 61 x 61 build square** and coasts at 0.6 of today's width, keeping today's coast shapes. Land
area drops to 41 %, width to 64 %.

- **Fallback if 61 feels cramped: 69.** If the owner wants even less: **53** also finishes the game, but a very large
  Center base no longer fits.
- **One size for all.** Only the Center carries a real base, so smaller outer Islands are possible, but the grid size and
  the named Zones are global in the Sim, art builders and saves. Variety comes from the coasts, as today.
- **Camera stays as it is** (15 / 20 / 30 / 60 / 120 cells wide, start 30). Smaller Islands do the work.

## Evidence

"Measured" = simulation or the real coast tiles. "Estimated" is marked.

### Today is mostly empty

| Measured | 93 today | 61 |
|---|---|---|
| Landmass, average of 11 (cells) | 142 x 143 | 91 x 91 |
| Land cells per Island | 15,032 | 6,197 |
| Screens wide x high at start zoom (30 x 16.9 cells) | 4.7 x 8.5 | 3.0 x 5.4 |
| Screens wide x high at farthest zoom (120 x 67.5) | 1.2 x 2.1 | 0.8 x 1.4 |
| Whole world (cells) | 668 x 819 | 428 x 447 |
| Node field | 43 x 43 | 35 x 35 |
| Center base at the ending, tight / loose lanes (bounding box) | 32 x 22 / 32 x 45 | 29 x 30 / 46 x 45 |

The finished bot game has 31 player buildings on the Center (294 of 8,649 cells), 4 on Fishing, 2 on Thunder, 1 on
Celestial and none on the other seven.

### A full game still fits

Full 11-Island runs, human pacing, real balance, at each layout's own scene positions. None got stuck.

| Run | 93 | 61 |
|---|---|---|
| seed 777 | 3:13:01 | 3:09:13 |
| seed 1 | 3:14:44 | 3:10:30 |
| seed 2 | 3:14:38 | 3:10:53 |
| seed 3 | not run | 3:05:07 |
| seed 777, loose 3-cell lanes | 3:16:56 | 3:14:50 |
| seed 1, loose 3-cell lanes | not run | 3:12:23 |
| no requests | 3:09:35 * | 3:02:07 |
| expert | 2:24:59 * | 2:26:50 |

\* run at the older, closer `WORLD.islands` positions.

Unlock gaps at 61 are 8.6 to 27.1 min (target 8 to 30). Others finished too: 69 in 3:09:35 and 3:09:40, 53 in 3:12:18
and 3:11:02, 49 in 3:05:38.

### Room for a player who builds more

A "completionist" set of 212 buildings (1,404 cells, about 5x the bot's base) packed on the Center alone:

| Grid | 1-cell lanes | 2-cell lanes |
|---|---|---|
| 93 | 212 | 212 |
| 69 | 212 (+59 more) | 199 |
| **61** | **212 (+1 more)** | **165** |
| 57 | 179 | 149 |
| 53 | 159 | 135 |
| 49 | 133 | 122 |

**61 is the smallest tested size where the whole set fits on one Island.** Every other Island has room for about 106
3x3 buildings with 2-cell lanes.

## Layout (61 cells, rows and cols from 0, inclusive)

| Zone | Rows | Cols |
|---|---|---|
| corners, cornerTL / TR / BL / BR | 0-12 or 48-60 | 0-12 or 48-60 |
| centre | 13-47 | 13-47 |
| midTop | 0-15 | 20-40 |
| midLeft | 23-37 | 0-12 |
| clayField | 50-58 | 50-58 |
| quarryField | 50-58 | 2-10 |
| springField | 2-10 | 2-10 |
| woodField | 7-15 | 26-34 |
| sandField | 26-34 | 2-10 |
| treeSpot (new; Spirit Tree, was midTop) | 11-14 | 28-31 |
| marsh | 20-40 | 17-43 |
| marshShore (4 rects) | 13-19, 41-47, 20-40, 20-40 | 13-47, 13-47, 13-16, 44-47 |
| peakHeart | 28-32 | 28-32 |

- Altar (28,28). Dragon (4,4). **Shrine row 1, col 28**; keep rows 0-7 x cols 26-34 clear. Pond keeps its 14 x 10 size,
  centred on cell (30,30).
- `GRID.nodeScale` 9 replaces the area formula (15 at 93, 6 at 61): a little denser than today, so fields still look full.
- Requester anchors as x,y: lin 22,18; kang 17,6; jiang 25,10; tian, qingyun, ouyang, he, lei 29,10; yao, mo 29,50;
  xuan 29,49.

Island positions (cells). At least 14 cells of sky between coasts, plus 14 for the underside vertically:

| Island | Today (scene) | New |
|---|---|---|
| farm | -44,0 | 9,0 |
| center | 123,0 | 123,0 |
| mine | 299,0 | 234,0 |
| grove | -44,221 | 9,126 |
| fishing | 123,221 | 123,126 |
| volcano | 299,221 | 234,126 |
| ravine | 475,221 | 342,126 |
| lotus | -44,442 | 9,249 |
| tribulation | 123,442 | 123,249 |
| thunder | 299,442 | 234,249 |
| celestial | 123,-221 | 123,-118 |

**Found on the way:** `WORLD.islands`, `islands.json` and the ADR 0007 table hold an older, closer layout. The scene wins
at boot, so the real game's Islands are 167-176 cells apart horizontally and 221 vertically. This change makes all four agree.

## Balance effects

- **Pacing:** 1-3 % faster with main-path play. The Mine gap is the thinnest at 8.6 min (floor 8).
- **Hauls, measured:** quarry to Altar 48 to 34 cells (9.0 to 6.4 s); Fishing bridge 221 to 117 cells (20.8 to 11.0 s; the rows were opened to 126 afterwards, about 11.9 s).
- **Bridges, measured** (one busy Fishing to Center pair): 2.80 items/s in the real 93 scene (221 rows), 4.83/s at 61
  (117 rows), 4.82/s at the final 126 rows. The documented design value is 4.8/s (`balance.md`), and the bot's pacing was tuned at it: the old
  `WORLD.islands` had the two Islands 126 rows apart (4.82/s) while the scene had them 221 apart. So `bridge.speed` stays
  340 and the shorter layout restores the design value. Players will see bridges move about 1.7x more than before.
- **Bot at 61, measured** (final data, human pace, seeds 777, 1-5): ending 3:06-3:11, no stuck or broken runs, Island gaps
  8.6-26.4 min. Lowest gap per seed: 777 8.6, 1 8.7, 2 8.7, 3 8.8, 4 8.7, 5 8.6 (always the Mine). The next thinnest is
  Tribulation at 8.9-9.1.

## Saves: nothing the player owns may be lost

`Assets/_Project/Scripts/Sim/Save/GridShrink.cs`, called by `SaveCodec` on every save made on a larger grid. Per Island:

1. Altar, Dragon, Shrine and requesters go to their new anchors.
2. Buildings near a landmark (Altar, generator field, spring, pond) keep their exact place relative to it. Groups move together.
3. What does not fit takes the nearest legal free spot, big buildings first.
4. If the Island is full, the building moves whole to another open Island; only its links and bridge pair are cleared.
5. If nothing is free, it waits in `GameState.parked` with its contents (`ParkingSystem`).
6. Contents, upgrades, recipes, paid costs, ids and links stay. Loose items, wisps and half-chopped drops move along;
   sky cargo lands at its bridge. Nodes and enemies regenerate.

Measured on six finished 93-cell games: 27-29 of 38 buildings kept their exact relative place, 9-11 were nudged, none
changed Island. An overfull world of 471 buildings lost nothing. With only the Center open and 500 buildings, 253 were parked.

**Built (schema 6, steps 2 and 3):**

- Waiting buildings are saved and retried at boot, on an Island that opens, and on the Island where something is demolished:
  home Island first, then any other open one. They are not refunded as ground items: the ground cap would evict them.
- The move runs after the schema 1 step (its refunds use the saved cells) and before steps 3 to 5 (they drop refunds at
  today's anchors). It does nothing when the save's `gridCells` is not larger than the grid. A missing or nonsense stamp
  means 93 before schema 6.
- A building outside the grid in a damaged save waits for a free place too, instead of being unreachable.
- Before the first write in a new schema `SaveService` copies the old file to `idle-grounds-save.json.v5-backup`
  (`SaveBackup`; never overwritten, a different old save gets `-2`, Reset keeps it). If the copy fails nothing is written and
  the player is told.
- Short toasts tell the player that the Islands shrank, how many buildings wait, and when they come back.
- One grid size: `GridDef.ShippedCells`. `Island.Cells` and the defaults use it; tests check it against the data and the
  imported database. The old layout is frozen in `tools/simtests/fixtures/layout-grid93.json` for the migration tests.

## Everything that depends on the size

Paths are under `Assets/_Project/Scripts/` unless they start with another folder. Line numbers are from commit 88e4376.

**One source:** `GRID.cells` in `game-data.json`. `Island.Cells` becomes a constant checked against it by a test.

| Place | Change |
|---|---|
| `Assets/_Project/Data/Source/game-data.json` | GRID, ZONES, WORLD.islands, SHRINE.anchor, REQUESTERS anchors, Spirit Tree zone; then re-import `GameDatabase.asset` |
| `Sim/Config/ConfigTypes.cs:80,481`, `Sim/Config/GameConfigJson.cs:26,151-154` | defaults 93, Shrine 44, fallback pitch 123 |
| `Sim/Config/PondShape.cs`, `Sim/Systems/NodeSystem.cs` | done on this branch (follow the grid; no change at 93) |
| `Sim/Systems/BuildingSystem.cs:360-411` | starter network cells are absolute; re-author |
| `Sim/Save/SaveCodec.cs:556-694`, `Sim/State/GameState.cs:411` | schema 6, `GridShrink`, parked list |
| `Game/` `Island.cs:8,17,31,34` | Cells 61, VisualMargin 42 to about 26 |
| `Game/` `CameraController.cs:43-44` | start row / col |
| `Game/Views/Islands/SkyPathSync.cs:21` | `tuck` 10 is wider than the thinnest new coast (about 5): use about 5 |
| `Editor/WorldBuilder.cs:39-53,70-97,232` | Zones from config instead of the copy; fallback positions |
| `Editor/IslandCoastBuilder.cs:13,33-38,199-340,1314-1417` | margins 8-30 to 5-18, islet reach 40 to 24, lobes x0.6; Respace must place all 11 |
| `Editor/IslandDressingBuilder.cs:1255,1277,1306-1333,1441-1455,1543-1573,1700` | snowfall, **plaza and Center path**, marsh, corners, pond |
| `Editor/CoreLoopBuilder.cs:520`, `Editor/BatchActs.cs:348`, `Editor/Batch.cs:404` | zone overlays, preview positions |
| `tools/bg/shots/*.json`, `tools/bg/tour/gen-specs.cjs` | absolute offsets and cells (x0.65; `world11` needs a new frame) |
| `docs/Design/islands.json` | `islandSize`, every col / row, Shrine, requesters; the Hub reads these |
| `CONTEXT.md`, ADR 0003 / 0007, `docs/guides/world.md`, `docs/art/ART-SPEC.md:19,151`, `docs/port/data-catalog.md`, `.claude/agents/world-designer.md` | the number 93 and the Shrine clear area |

No change needed: occupancy, ground, world, requester and build-cursor code already read the grid. There is no minimap.
`CoastCurves` is in absolute cells and stays, so curves keep their look.

**Rebuild:** 11 Island prefabs (ground, coast, cliffs, shadow, underside, veil, dressing, overlays, boundary), coast
atlases, Center path atlas, `Game.unity`, `GameDatabase.asset`. Background Islands: check placement.

**Tests:** with the data switched to 61, 50 of 211 run tests fail and all 7 playthrough tests pass. Most failures are
fixed coordinates: BuildingSystem 8, CombatAutomation 5, ConfigLoader 3, FlowLedger 1, GroundHand 3, IslandBridge 2,
Logistics 10, NewIslands 1, NodeSystem 3, Pond 2, Progression 3, SaveCodec 2, SaveMigration 1, Shrine 2. The other 4
are GridShrink, whose "old world" must then pin a 93 config. FlowLedger, SaveCodec and SaveMigration need a real look:
they follow from the starter cells or the v1 migration, not obviously from a literal.

## Build plan (in this order)

1. **Merge this branch.** No behaviour change at 93. Start after any Center path work has landed.
2. *(done)* **Tests first:** replace fixed coordinates with ones derived from the config. Gate green at 93.
3. *(done)* **Saves, still at 93:** schema 6, parked list and its retry, notice, v5 file backed up before the first v6 write.
4. *(done, `bg/size2b`; not to be merged without 5 to 7)* **Switch the Sim data to 61** (tables above), defaults, starter network. Gate with `--all` green.
5. *(done)* **Coasts and prefabs:** scale the coast generator, place all 11, `Island.Cells`, rebuild everything listed.
   Keep the approved silhouettes: compare each with its 93 version.
6. *(done)* **Center dressing:** plaza, path and spurs to the Shrine, Dragon and fields.
7. *(done)* **A test that `WORLD.islands` equals the scene's Island offsets (it can only pass once the scene is moved), camera margin, Sky Path tuck, snowfall, shot specs, docs, `islands.json`.**
8. **Milestone gate:** `run.sh --all`, Unity EditMode and PlayMode, the full 11-Island shot tour, and one load of a
   **copy** of the owner's save with an item-by-item comparison before and after.

Steps 4 to 7 must reach `master` together: Sim and art disagree in between.

**As built (steps 5 to 7):**

- The coast outline is still rolled on the 93-cell square, then drawn along 61 cells with its margins at 0.6: every seed keeps
  its silhouette. Coast 5-18 cells. Curves are smoothed with `BlurR` 3 (was 4).
- At the first positions five vertical pairs had only 5-12 cells of sky below the underside. The rows were opened to
  126 / 249 / -118 (from 117 / 236 / -112); every pair now has at least 14.
- One islet per Island at most, never on a Sky Path line, and none on Volcano, Ravine and Celestial (too close to a neighbour).
  Center, Farm, Lotus and Tribulation have one. With
  the old rule most fell below the smallest size that survives smoothing, and the Volcano's stood on its path to the Mine.
- `Island.VisualMargin` 26, Sky Path `tuck` 6, snowfall 16 cells past the square, decor fade `EdgeFade` 6, Center spurs
  12 cells long, ground patches thin out toward the coast instead of stopping at a fixed distance.
- The tree rings round the Center's two work fields are loose groves now (`NodeSystem.PlaceDecoGroves`), with their own random
  stream. Saves from the 93-cell game get them too.
- Margin scenery (`IslandProps`): one scene per 60 margin cells (was 48), and tall pieces only where there is land behind them.
- The veil's smoothed lower edge tapers off beside bays and islets; it used to leave straight strips of fog there.
- World/Rebuild All Islands For The Grid Size does the whole job again after a data change.

## Risks

1. **The owner's save.** Handled by step 3, the backup and the comparison. Highest stakes.
2. **Center path and plaza** are drawn from fixed cells and were reworked today: merge conflicts, visible seams.
3. **Thin coasts** (about 5 cells at the narrowest): edge decor, cliffs and Sky Path ends may look cramped. Not yet
   seen in game; only the schematic exists.
4. **Crowded north edge of the Center:** Shrine, Spirit Tree and Dragon are closer together.
5. **Mine gap 8.6 min** is near the floor; any later speed-up breaks the test.
6. **Stronger Spirit Bridges** than in today's scene (measured above, as designed).

## Study tools

`Tests/Sim/IslandSizeStudy.cs` replays full runs at any size (`IG_SIZE_STUDY`, `IG_SIZE_RUNS`, `IG_SIZE_CAPACITY`,
`IG_SIZE_NODESCALE`); it is skipped without them. `GridShrinkTests` uses its `Relayout`. Delete it once 61 is the data.
