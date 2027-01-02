using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IdleGrounds.Sim;
using NUnit.Framework;

namespace IdleGrounds.Sim.Tests
{
    /// <summary>ADR 0008: moving a 93-cell save onto the 61-cell grid loses nothing (<see cref="GridShrink"/>).</summary>
    public class GridShrinkTests
    {
        const int New = 61, Band = 13;

        static GameConfig Small() { var c = SimTestUtil.LoadDataConfig(); IslandSizeStudy.Relayout(c, New, Band, 9); return c; }

        /// <summary>Everything the player owns, item by item (loose, carried, stored, in stock, burning, flying, paid in).</summary>
        static SortedDictionary<string, int> Owned(GameState s, IEnumerable<Building> extra = null)
        {
            var d = new SortedDictionary<string, int>(StringComparer.Ordinal);
            void Add(string k, int q) { if (k != null && q != 0) d[k] = (d.TryGetValue(k, out int v) ? v : 0) + q; }
            void Counts(ItemCounts c) { if (c != null) foreach (var e in c) Add(e.item, e.qty); }
            void B(Building b)
            {
                Add("#" + b.type + (b.built ? "" : " (ghost)"), 1);
                if (b.item != null) Add(b.item, b.qty);
                if (b.inv != null) foreach (var h in b.inv) Add(h.item, h.qty);
                Counts(b.stock); Counts(b.paid);
                if (b.fuelQ != null) foreach (var f in b.fuelQ) Add("fuel " + f.item, 1);
                Add("disciples", b.disciples); Add("buns", b.buns);
                if (b.smeltDoneAt > 0) Add("running batch", 1);
            }
            foreach (var h in s.hand) Add(h.item, h.qty);
            foreach (var a in s.areas)
            {
                foreach (var g in a.ground) Add(g.item, 1);
                foreach (var w in a.wisps) Add(w.item, 1);
                foreach (var n in a.nodes) Counts(n.pending);
                foreach (var b in a.buildings) B(b);
            }
            foreach (var w in s.skyWisps) Add(w.item, Math.Max(1, w.qty));
            if (extra != null) foreach (var b in extra) B(b);
            return d;
        }

        static int Links(GameState s) => s.areas.Sum(a => a.buildings.Sum(b => b.links?.Count ?? 0));

        /// <summary>Shrinks a copy of the save, checks the books, reloads it through the codec and plays on for ten minutes.</summary>
        static GridShrink.Result Check(Simulation old, out GameState s)
        {
            string json = old.SaveJson();
            s = SaveCodec.Deserialize(json, SimTestUtil.LoadDataConfig(), old.Ctx.Now);
            var before = Owned(s);
            int links = Links(s);
            var cfg = Small();
            var res = GridShrink.Apply(s, cfg, 93);
            CollectionAssert.AreEqual(before, Owned(s, res.parked.Select(p => p.b)), "nothing the player owns is lost or doubled");
            if (res.otherIsland + res.parked.Count == 0) Assert.AreEqual(links, Links(s), "every lantern link kept");

            string moved = SaveCodec.Serialize(s, old.Ctx.Now);
            var back = SaveCodec.Deserialize(moved, cfg, old.Ctx.Now);
            CollectionAssert.AreEqual(Owned(s), Owned(back), "the codec keeps the moved save whole");
            var clock = new ManualClock((long)old.Ctx.Now);
            var sim = new Simulation(cfg, back, clock, new XorShiftRng(5));
            sim.Boot();
            foreach (var a in back.areas)
            {
                var seen = new Dictionary<(int, int), string>();
                foreach (var b in a.buildings)
                {
                    var (w, h) = cfg.BuildingSize(b.type);
                    Assert.That(b.row >= 0 && b.col >= 0 && b.row + h <= New && b.col + w <= New, a.key + " " + b.type + " on the grid");
                    for (int r = b.row; r < b.row + h; r++)
                        for (int c = b.col; c < b.col + w; c++)
                        {
                            Assert.IsFalse(seen.TryGetValue((r, c), out var o), a.key + ": " + b.type + " on " + o + " at " + r + "," + c);
                            seen[(r, c)] = b.type;
                        }
                }
                foreach (var g in a.ground) Assert.That(g.x >= 0 && g.y >= 0 && g.x <= New * 32 && g.y <= New * 32, a.key + " " + g.item + " on the Island");
                // every moved building still stands where a player could have put it
                foreach (var b in a.buildings.ToList())
                {
                    var d = cfg.Building(b.type);
                    if (d.indestructible || d.requester || b.type == "center" || b.type == "dragon" || d.ending) continue;
                    var nodes = a.nodes.Where(n => !n.isFixed).ToList();
                    a.nodes.RemoveAll(n => !n.isFixed); a.buildings.Remove(b); sim.Ctx.Occupancy.Invalidate();
                    string why = sim.World.PlaceReason(a.key, b.row, b.col, b.type);
                    a.buildings.Add(b); a.nodes.AddRange(nodes); sim.Ctx.Occupancy.Invalidate();
                    Assert.IsNull(why, a.key + " " + b.type + " at " + b.row + "," + b.col);
                }
            }
            for (int t = 0; t < 10 * 60 * 20; t++) { clock.Advance(50); sim.Tick(); if (t % 20 == 0) sim.AutomationTick(); }
            TestContext.WriteLine($"kept {res.kept}, nudged {res.nudged}, other Island {res.otherIsland}, parked {res.parked.Count}");
            return res;
        }

        static Simulation Base93(bool allOpen, ulong seed = 777)
        {
            var cfg = SimTestUtil.LoadDataConfig();
            var sim = SimTestUtil.NewSim(out _, seed, cfg, init: false);
            sim.Boot();
            if (allOpen) foreach (var f in sim.State.world.unlocked) f.unlocked = true;
            return sim;
        }

        [Test]
        public void SameGrid_IsLeftAlone()
        {
            var sim = Base93(false);
            string a = sim.SaveJson();
            var res = GridShrink.Apply(sim.State, SimTestUtil.LoadDataConfig(), 93);
            Assert.AreEqual(0, res.kept + res.nudged);
            Assert.AreEqual(a, sim.SaveJson());
        }

        [Test]
        public void StarterNetwork_KeepsItsShape()
        {
            var sim = Base93(false);
            Building Bench(GameState st) => st.Area("center").buildings.First(b => b.type == "workbench");
            Building Altar(GameState st) => st.Area("center").buildings.First(b => b.type == "center");
            var was = (Bench(sim.State).row - Altar(sim.State).row, Bench(sim.State).col - Altar(sim.State).col);
            var res = Check(sim, out var s);
            Assert.AreEqual(was, (Bench(s).row - Altar(s).row, Bench(s).col - Altar(s).col), "the workbench stays where it was, seen from the Altar");
            Assert.AreEqual(0, res.otherIsland + res.parked.Count);
            Assert.Greater(res.kept, res.nudged, "most buildings keep their exact place");
        }

        /// <summary>Every 3 x 3 spot of the old Island in use, out to its edges: more than the new Island can hold.</summary>
        [Test]
        public void OverfullIslands_MoveBuildingsOn_AndLoseNothing()
        {
            var sim = Base93(true);
            var rng = new System.Random(3);
            int Fill(string area, int step)
            {
                var a = sim.State.Area(area);
                int k = 0;
                for (int r = 0; r + 3 <= 93; r += step)
                    for (int c = 0; c + 3 <= 93; c += step)
                    {
                        string t = k % 5 == 0 ? "wisp_lantern" : k % 7 == 0 ? "forge" : "storehouse";
                        if (!sim.World.CanPlaceBuilding(area, r, c, t)) continue;
                        var b = new Building { id = a.nextBuildId++, type = t, row = r, col = c, built = true };
                        if (t == "storehouse") { b.item = "wood"; b.qty = rng.Next(1, 200); }
                        if (t == "forge") b.stock = new ItemCounts { { "iron_ore", 3 } };
                        if (t == "wisp_lantern") b.links = new List<Link>();
                        a.buildings.Add(b); sim.Ctx.Occupancy.BumpEpoch(); k++;
                    }
                return k;
            }
            int n = Fill("center", 4) + Fill("farm", 7) + Fill("fishing", 7);
            foreach (var a in sim.State.areas) a.ground.Add(new GroundItem { id = a.nextGroundId++, item = "jade", x = 92.5 * 32, y = 92.5 * 32 });
            var res = Check(sim, out _);
            Assert.Greater(res.otherIsland, 0, "the Center overflows to another open Island (" + n + " buildings)");
            Assert.AreEqual(0, res.parked.Count, "…which has room for everything");
        }

        [Test]
        public void OnlyTheCenterOpen_TooManyBuildings_AreParkedWhole()
        {
            var sim = Base93(false);
            var a = sim.State.Area("center");
            for (int r = 0; r + 3 <= 93; r += 3)
                for (int c = 0; c + 3 <= 93; c += 3)
                    if (sim.World.CanPlaceBuilding("center", r, c, "storehouse"))
                    { a.buildings.Add(new Building { id = a.nextBuildId++, type = "storehouse", row = r, col = c, built = true, item = "stone", qty = 7 }); sim.Ctx.Occupancy.BumpEpoch(); }
            var res = Check(sim, out _);
            Assert.Greater(res.parked.Count, 0);
            Assert.IsTrue(res.parked.All(p => p.b.item == "stone" && p.b.qty == 7), "with their contents");
        }

        /// <summary>A whole finished game on the 93-cell grid: the playthrough bot's last save (seed 777, loose 3-cell lanes, schema 5).</summary>
        [Test]
        public void FinishedGame_KeepsEveryBuildingOnItsIsland()
        {
            const string rel = "tools/simtests/fixtures/save-v5-grid93-finished-game.json";
            string path = rel;
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null && !File.Exists(path); d = d.Parent) path = Path.Combine(d.FullName, rel);
            Assert.IsTrue(File.Exists(path), rel);
            var cfg = SimTestUtil.LoadDataConfig();
            var st = SaveCodec.Deserialize(File.ReadAllText(path), cfg, 20_000_000);
            var sim = new Simulation(cfg, st, new ManualClock(20_000_000), new XorShiftRng(1));
            sim.Boot();
            var res = Check(sim, out _);
            Assert.AreEqual(0, res.otherIsland + res.parked.Count);
            Assert.Greater(res.kept, res.nudged);
        }
    }
}
