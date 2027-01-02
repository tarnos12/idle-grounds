using System.IO;
using IdleGrounds.Sim;

namespace IdleGrounds.Sim.Tests
{
    static class SimTestUtil
    {
        public const string DataPath = "Assets/_Project/Data/Source/game-data.json";
        static string _json;

        public static string Json => _json ??= File.ReadAllText(Resolve());

        // Unity runs tests with the project root as cwd; plain .NET (tools/simtests) runs from bin/, so walk up to the repo root.
        static string Resolve()
        {
            for (var dir = new DirectoryInfo(Directory.GetCurrentDirectory()); dir != null; dir = dir.Parent)
            {
                var p = Path.Combine(dir.FullName, DataPath);
                if (File.Exists(p)) return p;
            }
            return Path.Combine(Directory.GetCurrentDirectory(), DataPath);
        }

        /// <summary>
        /// Fresh config each call (tests may mutate it), with TEST scaling ON (timers ×0.2, costs ×0.5): the unit
        /// tests' expected numbers are written for it. The data itself ships with TEST off (ADR 0004) — use
        /// <see cref="LoadDataConfig"/> for the config exactly as the game loads it.
        /// </summary>
        public static GameConfig LoadConfig()
        {
            var cfg = GameConfigJson.Load(Json);
            cfg.test.enabled = true;
            return cfg;
        }

        /// <summary>Fresh config exactly as shipped (TEST off since balance pass 1).</summary>
        public static GameConfig LoadDataConfig() => GameConfigJson.Load(Json);

        public static Simulation NewSim(out ManualClock clock, ulong seed = 12345, GameConfig cfg = null, bool init = true)
        {
            cfg ??= LoadConfig();
            clock = new ManualClock(1_000_000);
            var state = GameState.CreateInitial(cfg, clock.NowMs);
            var sim = new Simulation(cfg, state, clock, new XorShiftRng(seed));
            if (init) sim.InitAllAreas();
            return sim;
        }

        // ---- places on an Island, from the config (ADR 0008: the grid size may change) ----

        public static ZoneRect Rect(this GameConfig c, string zone) => c.ZoneRects(zone)[0];
        /// <summary>Top-left cell of a <paramref name="size"/> x <paramref name="size"/> thing in the middle of a zone.</summary>
        public static (int r, int c) MidOf(this GameConfig cfg, string zone, int size = 1)
        {
            var z = cfg.Rect(zone);
            return (z.r0 + (z.r1 - z.r0 + 1 - size) / 2, z.c0 + (z.c1 - z.c0 + 1 - size) / 2);
        }
        /// <summary>The Altar's top-left cell (the middle of the grid).</summary>
        public static (int r, int c) Altar(this GameConfig cfg) => ((cfg.grid.cells - 5) / 2, (cfg.grid.cells - 5) / 2);
        /// <summary>Open build land on the Center: inside the Altar clearing, near its north-west corner.</summary>
        public static (int r, int c) Open(this GameConfig cfg) { var z = cfg.Rect("centre"); return (z.r0 + 5, z.c0 + 5); }
        /// <summary>Open build land on the Center, south-west of the Altar (the starter Workbench's place).</summary>
        public static (int r, int c) BelowAltar(this GameConfig cfg) { var a = cfg.Altar(); return (a.r + 11, a.c - 8); }
        /// <summary>Build land on an outer Island's northern rim, right of the middle.</summary>
        public static (int r, int c) Rim(this GameConfig cfg) => (5, cfg.grid.cells - 33);
        public static (int r, int c) Plus(this (int r, int c) p, int dr, int dc) => (p.r + dr, p.c + dc);
        public static Building PlaceBuilt(this BuildingSystem s, string area, string type, (int r, int c) at, string lockItem = null, bool starter = true) => s.PlaceBuilt(area, type, at.r, at.c, lockItem, starter);
        public static Building PlaceGhost(this Simulation s, string area, string type, (int r, int c) at) => s.PlaceGhost(area, type, at.r, at.c);
        public static string PlaceReason(this Simulation s, string area, string type, (int r, int c) at) => s.PlaceReason(area, type, at.r, at.c);

        public static int CountGround(AreaState a, string item)
        {
            int n = 0;
            foreach (var g in a.ground) if (g.item == item) n++;
            return n;
        }

        public static int CountSpawner(AreaState a, string kind)
        {
            int n = 0;
            foreach (var x in a.nodes) if (x.spawnerKind == kind) n++;
            return n;
        }

        public static Node FirstOfKind(AreaState a, string kind)
        {
            foreach (var x in a.nodes) if (x.kind == kind) return x;
            return null;
        }
    }
}
