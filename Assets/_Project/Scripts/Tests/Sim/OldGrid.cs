using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;

namespace IdleGrounds.Sim.Tests
{
    /// <summary>The world before ADR 0008 (93-cell Islands, frozen layout) and a smaller one, for the save migration tests.</summary>
    static class OldGrid
    {
        public const int Cells = 93, SmallCells = 61;

        public static string FixtureText(string name)
        {
            string rel = "tools/simtests/fixtures/" + name, path = rel;
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && !File.Exists(path); d = d.Parent) path = Path.Combine(d.FullName, rel);
            Assert.IsTrue(File.Exists(path), rel);
            return File.ReadAllText(path);
        }

        /// <summary>Today's items, buildings and recipes on the old 93-cell layout (real balance).</summary>
        public static GameConfig Config()
        {
            var cfg = SimTestUtil.LoadDataConfig();
            var o = (JsonObject)MiniJson.Parse(FixtureText("layout-grid93.json"));
            int I(object v) => (int)(double)v;
            List<object> L(JsonObject p, string k) => (List<object>)p.Get(k);
            cfg.grid.cells = I(o.Get("cells")); cfg.grid.nodeScale = 0;
            cfg.zones.Clear();
            foreach (var z in ((JsonObject)o.Get("zones")).Entries)
                cfg.zones.Add(new ZoneDef { key = z.Key, rects = ((List<object>)z.Value).ConvertAll(r => { var q = (List<object>)r; return new ZoneRect(I(q[0]), I(q[1]), I(q[2]), I(q[3])); }) });
            var isl = (JsonObject)o.Get("islands"); var rqs = (JsonObject)o.Get("requesters");
            foreach (var r in cfg.regions) { var p = L(isl, r.key); r.islandCol = I(p[0]); r.islandRow = I(p[1]); }
            foreach (var r in cfg.balance.requesters) { var p = L(rqs, r.id); r.row = I(p[0]); r.col = I(p[1]); }
            cfg.balance.shrine.row = I(L(o, "shrine")[0]); cfg.balance.shrine.col = I(L(o, "shrine")[1]);
            foreach (var fx in cfg.Region("center").fixtures) if (fx.kind == "spirittree") fx.zone = (string)o.Get("spiritTreeZone");
            return cfg.Build();
        }

        /// <summary>The smaller world: the shipped data once it is that small, else the 93 layout re-laid (<see cref="IslandSizeStudy.Relayout"/>).</summary>
        public static GameConfig Small()
        {
            var cfg = SimTestUtil.LoadDataConfig();
            if (cfg.grid.cells > SmallCells) IslandSizeStudy.Relayout(cfg, SmallCells, 13, 9);
            return cfg;
        }
    }
}
