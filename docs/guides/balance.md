# Balance guide (Balance designer)

Agent: `.claude/agents/balance-designer.md` (opus).

## Purpose
Own the numbers: recipes, timers, costs, Tributes, request costs, automation levels, hand caps, enemy and spawn tuning, and the playthrough bot that proves the pacing. Duties of an "AI designer" (making the bot play well enough to be a gauge) also live here.

## Current state of this game
**Targets** (ADR 0004 as amended by ADR 0007 section 6):
- Ending (Heavenly Gate) at human pacing with the greedy request policy: **about 3:00, accepted band 2:30-3:30**.
- No-requests policy must still end, **at most 4:15** (proof that requests are optional). Completionist (33/33) about 4 h.
- Tribute timestamps (first guesses): Mine 0:08, Fishing 0:20, Farm 0:32, Grove 0:48, Volcano 1:05, Lotus 1:25, Thunder 1:45, Ravine 2:05, Tribulation 2:25, Celestial 2:40, Gate 3:00. Dragon 3 about 1:10, Dragon 4 about 2:20. Every Island gap 8-30 min.
- Hands early, machines win: first 20-30 min mostly hand work; automation >= 5x hand mid-game. Spirit Bridges beat hand-carrying. TEST mode is a dev toggle, off by default.

**Latest measured numbers**
- **61-cell Islands (2027-01-02, ADR 0008 step 4):** ending 3:05-3:12 over seeds 777 and 1-5 (final map, rows 126 apart), mid-run auto/hand 5.8-8.1x, lowest Island gap 8.6-8.8 min (Mine, floor 8), no-requests run 3:06. One Fishing to Center bridge pair: 4.82 items/s (126 rows, speed 340). In the 93-cell scene it was only 2.80, because the scene had the Islands 221 rows apart and the data, which the bot and the test use, 126. Design value 4.8/s, so the speed stays 340.
- **ADR 0007 Phase 2 (2026-12-24, Sky-Bridge Shrine, fixed order, 7 Islands):** the bot pays Tributes at the Shrine (Mine, Fishing, Farm, Grove, Volcano, Celestial). Order levers: Grove before Invest 1, Volcano before Invest 2, Celestial before Dragon 4; the Farm chain (spd_f, act_f, auto_f) in Invest 1 (it was the mid-run wheat hand work); 3rd + 4th Herb Garden before Dragon 4. Tributes trimmed: Fishing (iron_ore/brick/plank 20 -> 15), Farm (iron_bar 15 -> 10, charcoal 20 -> 15), Volcano (spirit_herb 20 -> 10, paper 15 -> 10, qi_elixir/spirit_buns 10 -> 6); interim Celestial obsidian 15, firestone 5, glass 15, jade 10, spirit_stone 15. Bot fix: a converter used by an outer craft is reserved (Spirit Buns + Flour share the Mill). Human pace, seeds 777 / 1 / 2 / 12345: ending **2:51:52 / 2:50:36 / 2:50:48 / 2:54:11**; mid-run auto/hand **6.09 / 6.25 / 5.87 / 6.11**; seed 777 Islands at 0:09 / 0:22 / 0:37 / 0:55 / 1:21 / 1:34, Dragon 4 1:56 (gaps 9-26 min). Pre-Shrine order levers that did not help: auto_f first in Invest 2 (mid 4.26), Farm speed nodes in Invest 3 (auto_f needs them; 4.37).
- **Empty-start rebalance (2026-11-04, 7 Islands, no starter buildings):** one lever, Mine rock (`AREAS.mine.tiers[0]`) clay drop 1 -> 0-1. Cause found with the bot's new per-window breakdown: the bot (and a new player) builds no hauling line on the Mine, the rock by-product clay piled up to `autoSkipLoose` (120 loose), Mine Automation paused from 0:40 to the end, and stone went back to hand work. Human pace, seeds 777 / 1 / 2: ending 2:33:32 / 2:33:25 / 2:34:39 -> 2:33:46 / 2:39:09 / 2:36:13; mid-run auto/hand 3.77 / 4.06 / 3.89 -> **9.13 / 6.24 / 7.98** (extra seeds 12345 / 3 / 4: 6.58 / 8.86 / 5.10, endings 2:35-2:42). First 20 % stays hand work (0.43-0.50). Dragon 2 (60 clay) is about 1 min later. Expert seed 12345: 1:48:05 -> 1:51:45 (mid 4.30 -> 3.22; expert has no ratio assertion). The test floor is back to 5x.
- The bot report now prints, per 5-minute window, the top hand items, top automatic items and "auto skipped (s)" (seconds an Island's Automation skipped a yield type because too much lay loose), plus hand/auto totals by item. Read these first when the ratio moves.
- Phase 1 bot (7 Islands, no requests yet): **2:12:27** human pace start to the ending. This is *before* Shrine, requests and the 4 new Islands, so it is a floor, not the target.
- Balance pass 1 (`docs/port/balance-pass-1.md`): first ascension human 2:09:40, expert 1:35:39. Auto/hand per 15 min: 0.7, 0.8, 3.7, 3.7, 8.0, 185, 8.9, inf, 9.5; mid-run 7.8x human, 16.6x expert. Bridge 4.8 items/s vs 1.7-2.3 by hand.
- Tests: fast .NET 167-168, all 169-171 including Slow playthroughs; Unity EditMode 175/175 at Phase 1.

**Bot** (`Assets/_Project/Scripts/Tests/Sim/PlaythroughBot.cs`, `PlaythroughBotTests.cs`): uses only the Sim command API with real input limits; pacing profiles *expert* and *human* (island pan 1 s / 2 s, cursor speed, 300 ms per new target); a goal stack with a recursive `Acquire(item, n)`. ADR 0007 asks for two policies (greedy, no-requests) and assertions: Tributes in order, gaps 8-30 min, auto >= 5x hand, no Tribute item needed before its source Island. Seeds used: 777, 1, 2, 12345.

**Encounters:** Fox (essence), Boar (bone, lured with Beast Bait), Azure Wolf (Ravine; hp 12, pair; beast_bone + beast_core). CombatSystem moves to per-Island enemies (ADR 0007). Keep it gentle: calm tone, no blood.

## Rules to enforce
1. Measure with the bot before and after; one lever at a time; keep seeds fixed.
2. Quantities may move; Island order may not. Cut Tribute quantities or Dragon 4 needs before cutting content.
3. Tribute items 5-20 each; hand-only raws <= 20.
4. Do not re-run `tools/data-export` (overwrites tuned data).
5. Mid-run auto/hand stays in 5-10x; if it jumps toward 20x, add hand-only demand or slow free machine items (past fixes: slower Herb Garden, fewer Mine rocks).
6. Utility bonuses (e.g. -5 % timers, +15 % wisp speed) are read via `Requests.Bonus(key)`; check stacking never makes a stage trivial.

## Checklists
- **Before a data change:** record bot baseline (both policies, 3+ seeds).
- **After:** table of Island/Dragon/ending timestamps, auto/hand windows, invariants held, a note on tedious waits.
- **New recipe/building:** inputs available at that point? output consumed by something? payback time vs hand work?
- **New enemy/spawn:** drops needed by a recipe; respawn vs automation click rate.

## Open issues
- Ending will move from about 2:10 to about 3:00 once 4 Islands, Shrine and requests land; the bot policies are not written yet (ADR 0007 step 5).
- Flaky PlayMode test `Logistics_WispLaunches_ConverterCompletes` (timing) hides real wisp-timing regressions.
- Tribute quantities for Islands 6-10 are first guesses.
- Automation is node-regrow-bound, not click-bound; lowering `AUTOMATION_CLICKS` barely moves it. In the empty start it is also **saturation-bound**: a node pauses when any of its yield types has 120 loose on the ground. Mine stone is still skipped late in the run (now on surplus stone, which is fine), and Center leaves and Farm wheat/cotton sit saturated most of the run. A by-product that piles up silently pauses the main product; watch "auto skipped" when adding multi-drop nodes.
- Farm -> Grove gap closed (2026-12-08): was 33-36 min (Farm 22:30, Grove 56:05, seeds 777/1/2: 33.6 / 35.3 / 35.7 min) because the bot only unlocked the Grove when Dragon 4 needed herbs. Cause was bot ordering, not data: it now pays the Grove Tribute (wood 150 + algae 100) right after the bridge step, before Invest 2. Gaps 21.4 / 21.9 / 22.7 min (Grove 43:52 / 43:14 / 46:47); endings 2:34:39 / 2:33:30 / 2:37:15 (before 2:35:18 / 2:35:19 / 2:39:00); mid-run auto/hand 7.6 / 7.2 / 7.7 (before 8.5 / 7.8 / 6.7). No game-data.json change. New open gap: Grove -> Volcano closed below.

## Owner feedback that constrains this role
- `owner-picks-2026-10-12-requesters.json` / `owner-picks-2026-10-12.json`: Tributes of 5 items x 5-20 so automation is the reliable route; requests never gate; fixed order; vows removed (no challenge modifiers).
- The 2026-10-07 target (2-3 h first run, hands then machines) was set by the owner in the ADR 0004 session; ADR 0007 raises it to about 3 h because of four more Islands.
- Grove -> Volcano gap closed (2026-12-08): was 52 min (Grove 43:52 / 43:14 / 46:47, Volcano 1:35:23 / 1:34:30 / 1:37:30; seeds 777/1/2). Bot ordering again, not data: the Volcano Tribute is only iron_bar 60, but the bot unlocked it after Dragon 4. It now pays it right after Invest 2. Gaps 18.7 / 18.5 / 18.8 min (Volcano 1:02:36 / 1:01:46 / 1:05:35); endings 2:34:38 / 2:33:27 / 2:37:06 (before 2:34:39 / 2:33:30 / 2:37:15); mid-run auto/hand 5.11 / 5.33 / 4.96 (before 7.6 / 7.2 / 7.7), so mid-run is now at the floor of 5x (seed 2 is 0.04 under; the test asserts seed 777 only). Paying it before Invest 2 gave a 7.4 min gap and mid 4.7-5.6, so rejected. No game-data.json change. Open: Volcano -> Celestial is now about 43-45 min (last Island of the 7-Island order; the 11-Island order replaces it).
