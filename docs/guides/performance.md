# Performance guide (Performance reviewer)

Agent: `.claude/agents/performance-reviewer.md` (sonnet).

## Purpose
Keep the game fast, light on memory and small to ship and store. Measure first, then report; fix only small clear problems unless asked.

## Current state of this game
- **GC targets (HANDOFF):** `Sim.Tick` is near-zero GC (about 0.9 allocations per tick). View queries on `Sim` are non-allocating (cached buffers) and views refresh every frame (throttles were dropped because they were no longer needed). Game code is about 1 allocation per frame; the Game View toolbar adds about 190 allocations per frame in the editor only.
- **Tests that guard it:** `SimTickAllocTests` and `NonAllocQueries_DoNotAllocate` are `UnityOnly` (profiler counters), so they only run inside Unity, not in the fast .NET gate. `NonAllocQueryTests.cs` covers the query side. The GC byte counter is process-wide, so the tests take the minimum over 5 windows (a one-off 12 KB flake came from editor / MCP noise).
- **Architecture helps:** `IdleGrounds.Sim` is pure C#; pooled Node, GroundItem and Wisp views; wisps and ground items are the main object counts. FlowLedger tracks produced / consumed / lost per item (check its cost with 11 Islands).
- **Size:**
  - `Game.unity` was split in 2026-10-12: 78 MB to 0.4 MB. Each Island's generated hierarchy is now a prefab in `Assets/_Project/Prefabs/Islands/Generated` at 10-12 MB each (11 Islands approximately 120-130 MB total; GitHub's limit is 100 MB **per file**, so each prefab is fine, but the repo grows). Menu `Idle Grounds/World/Save Islands To Prefabs`; builders wrap edits in `using (IslandPrefabs.Edit())`.
  - Builds (2026-12-30): Windows 114 MB (runs clean, muted smoke test), WebGL 31 MB (gzip + decompression fallback; not launched).
- **WebGL specifics:** single-threaded, no `File.Replace`, saves flushed to IndexedDB (`IdbSync.jslib`); keep GC pressure low, avoid big textures and per-frame allocation.
- **Save:** autosave every 5 s to `persistentDataPath/idle-grounds-save.json` (corrupt file becomes `.bak`); size grows with requests and Islands.
- **Frame time:** no hard budget exists yet; treat 16.6 ms (60 fps) as the target on a mid laptop and measure.

## Rules to enforce
1. No allocations in `Sim.Tick`, view syncs, `Update` or hot loops; no LINQ, no `foreach` over `List<T>` interfaces, no string building per frame, no `GetComponent` / `Find*` per frame.
2. New per-Island systems must scale linearly with 11 Islands and be pooled.
3. Textures: Point filter, no mipmaps for pixel art; consider atlases / Sprite Atlas (`unity:manage-sprite-atlas` skill) before adding hundreds of sprites; no oversized sources.
4. Keep each file < 100 MB and the scene tiny; report repo growth per PR.
5. Measure on a player build or the Profiler, not the editor overlay.
6. Report numbers, not feelings; keep the baseline table below current.

## Measuring textures and running a build silently
- Menu `Idle Grounds/Project/Texture Memory Report` lists every texture the scene loads (`Logs/bg/textures.csv`).
- Generated Island textures stay uncompressed and pixel-exact; memory is saved by not storing empty pixels: `VeilArt.PackBlocks`
  (halo ring as 32-px blocks, one sprite), `CoastCurves.Atlas` (pieces trimmed + row-packed), veil masks one channel (Alpha8).
  Menus `World/Rebuild Veil Halos (from the veil masks)` and `World/Repack Coast Atlases` redo only that step.
- Player test run: `IdleGrounds.exe -mute -logFile <file>` with `IDLEGROUNDS_SAVE_DIR` set (desktop builds honour it). `-mute` starts no
  sound and holds the listener at 0; the log line `[Launch] -mute` shows the save folder in use. Unity itself still writes its
  window size to the registry, and engine analytics files to the real persistentDataPath/Unity folder when the editor has flipped
  `ProjectSettings/UnityConnectSettings.asset` m_Enabled to 1 (committed value 0: revert it before a build).

## Checklists
- **Per gameplay change:** run the fast tests; at a milestone run the UnityOnly alloc tests headlessly; compare Sim.Tick ms and GC.
- **Per world / art change:** draw calls, tilemap count, camera bounds at all 11 Island positions, sky tiling, prefab sizes (`ls -l` on prefabs), WebGL build size.
- **Per build:** build size, startup time, first-frame hitch, 10-minute soak (memory flat?).
- **Per new effect:** pooled? Calm-mode aware? per-frame cost.

## Baseline table (fill in as you measure)
| Metric | Last value | Date | Budget |
|---|---|---|---|
| Sim.Tick allocations per tick | about 0.9 | 2026-10-07 | near 0 |
| Game code allocations per frame | about 1 | 2026-10-07 | near 0 |
| Game.unity | 0.4 MB | 2026-10-12 | < 5 MB |
| Island prefab (each) | 10-12 MB | 2026-10-12 | report growth |
| Textures loaded with Game.unity | 216 MB with the textures of all 11 Islands, v6.58 (167 MB with Center + Mine only; `Art/Islands/Coast` is 53 MB: about 4-5 MB ground per Island, 3.7 MB marsh water) | 2027-01-02 | report growth |
| - veil halos / veil masks | 32.5 / 16.5 MB (were 264 / 66) | 2026-12-30 | |
| - coast walls / edges / ground | 32 / 26 / 22 MB (were 67 / 50 / 33) | 2026-12-30 | |
| Windows build on disk | 114 MB (was 117; 668 before LZ4HC) | 2026-12-30 | report growth |
| WebGL build on disk | 31 MB (was 33) | 2026-12-30 | report growth |
| Windows player, fresh run, 960x540, 1 min | private 1240 MB (was 1605), GPU 375 MB (was 746) | 2026-12-30 | none set |
| Windows start to first autosave | 4-5 s | 2026-12-30 | none set |
| Frame time / FPS | not measured | | 16.6 ms proposed |

## Open issues
- Frame time has never been recorded in a build.
- Ground tilemap orders are set in one place, `Scripts/Editor/GroundOrder.cs`; `IslandGroundTests` fails when two overlapping ones tie.
- Camera underside limit and per-Island tilemaps under the new layout are unmeasured.

## Owner feedback that constrains this role
- `owner-picks-2026-10-12.json`: move generated Island dressing out of `Game.unity` (done) and "We need everything on GitHub": do not solve size by dropping files from git.
- `owner-picks-2026-10-12-team.json`: all measurement runs happen in the background copy.
