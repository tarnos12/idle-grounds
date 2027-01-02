using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

namespace IdleGrounds.Sim.Tests
{
    /// <summary>ADR 0008 through the save codec: schema 5 saves of the 93-cell Islands load on smaller ones, building by building.</summary>
    public class SaveGridChangeTests
    {
        const double Now = 20_000_000;

        static string V5(GameState s) => AsV5(SaveCodec.Serialize(s, Now));
        static string AsV5(string json)
        {
            string stamp = "\"schemaVersion\":" + GameState.SchemaVersion;
            StringAssert.Contains(stamp, json);
            return json.Replace(stamp, "\"schemaVersion\":5").Replace("\"parked\":[],", "");
        }

        static GameState Load(string json, GameConfig cfg)
        {
            Assert.IsTrue(SaveCodec.TryDeserialize(json, cfg, Now, out var s, out var why), why);
            return s;
        }

        /// <summary>A busy old world: three open Islands, stock, fuel, a half-done batch, disciples, a loaded bridge pair, cargo in
        /// the sky, wisps in flight, a half-chopped node, upgrades, requests, installments.</summary>
        static GameState Busy()
        {
            var cfg = OldGrid.Config();
            var sim = SimTestUtil.NewSim(out var clock, 11, cfg);
            var S = sim.State;
            foreach (var k in new[] { "mine", "fishing" }) S.world.SetUnlocked(k, true);
            S.quest.idx = cfg.quests.Count; S.dragon.stage = 2;
            var c = S.Area("center");
            var pav = sim.Buildings.PlaceBuilt("center", "meditation_pavilion", (64, 30), starter: false); pav.disciples = 2; pav.buns = 7;
            var kiln = c.buildings.First(b => b.type == "kiln");
            kiln.stock = new ItemCounts { { "clay", 9 } }; kiln.smeltDoneAt = 1_500_000; sim.Fuel.AddItem(kiln, "charcoal");
            c.buildings.First(b => b.type == "storehouse" && b.item == "stone").qty = 123;
            var ghost = sim.PlaceGhost("center", "workbench", (30, 30)); ghost.paid.Set("wood", 3);
            var send = sim.Buildings.PlaceBuilt("fishing", "spirit_bridge", (22, 14), starter: false);
            var recv = sim.Buildings.PlaceBuilt("center", "spirit_bridge", (26, 60), starter: false);
            Assert.IsNull(sim.PairBridges("fishing", send.id, "center", recv.id));
            send.inv.Add(new HandStack("water", 40));
            for (int i = 0; i < 60; i++) { clock.Advance(50); sim.Tick(); }
            Assert.Greater(S.skyWisps.Count, 0, "cargo in the sky");
            Assert.Greater(S.areas.Sum(a => a.wisps.Count), 0, "wisps in flight");
            var bush = c.nodes.First(n => n.spawnerKind == "bush"); sim.Harvest("center", bush.id);
            Assert.IsTrue(c.nodes.Any(n => n.pending != null && n.pending.Count > 0), "a half-chopped bush");
            c.upgrades.speed = 2; c.upgrades.quarry = 1; S.Area("mine").upgrades.automation = 1;
            S.hand.Add(new HandStack("iron_ore", 6)); S.bonuses.Set("haste", 1);
            S.requests.done.Add(cfg.balance.requesters[0].requests[0].id);
            var next = cfg.ShrineOrder.First(k => !S.world.IsUnlocked(k));
            S.world.unlockPaid.Add(new RegionPaid { region = next, paid = new ItemCounts { { cfg.Region(next).tribute[0].item, 1 } } });
            return S;
        }

        /// <summary>A building without its place.</summary>
        static string Whole(Building b)
        {
            int r = b.row, c = b.col, id = b.id; var l = b.links;
            b.row = b.col = b.id = 0; b.links = null;
            try { return SaveCodec.Serialize(new GameState { parked = { new ParkedBuilding { area = "", building = b } } }, 0); }
            finally { b.row = r; b.col = c; b.id = id; b.links = l; }
        }

        static string Everything(GameState s)
        {
            // everything that is not a place: blank the areas down to their upgrades
            var areas = s.areas; var sky = s.skyWisps; var parked = s.parked; int g = s.gridCells;
            s.areas = areas.ConvertAll(a => new AreaState(a.key) { upgrades = a.upgrades }); s.skyWisps = new List<SkyWisp>(); s.parked = new List<ParkedBuilding>(); s.gridCells = 0;
            try { return SaveCodec.Serialize(s, 0); }
            finally { s.areas = areas; s.skyWisps = sky; s.parked = parked; s.gridCells = g; }
        }

        [Test]
        public void V5Save_MovesOntoTheSmallerGrid_NothingIsLost_BuildingByBuilding()
        {
            string json = V5(Busy());
            var old = Load(json, OldGrid.Config());
            var s = Load(json, OldGrid.Small());
            Assert.IsNull(old.gridMove, "the same grid: nothing moves");
            Assert.IsNotNull(s.gridMove);
            Assert.AreEqual((GameState.SchemaVersion, OldGrid.SmallCells), (s.schemaVersion, s.gridCells));
            Assert.AreEqual(0, s.parked.Count + s.gridMove.otherIsland, "room for all");
            CollectionAssert.AreEqual(GridShrinkTests.Owned(old), GridShrinkTests.Owned(s), "every item, loose, stored, flying or paid in");
            Assert.AreEqual(Everything(old), Everything(s), "hand, upgrades, unlocks, installments, requests, quests, statistics, clocks");
            foreach (var a in old.areas)
            {
                var n = s.Area(a.key);
                Assert.AreEqual(a.buildings.Count, n.buildings.Count, a.key);
                foreach (var b in a.buildings)
                {
                    var m = n.BuildingById(b.id);
                    Assert.IsNotNull(m, a.key + " " + b.type + " keeps its id");
                    Assert.AreEqual(Whole(b), Whole(m), a.key + " " + b.type + ": contents, recipe, fuel, batch, disciples, bridge partner");
                    CollectionAssert.AreEqual(b.links?.Select(l => (l.from, l.to)), m.links?.Select(l => (l.from, l.to)), "links");
                }
                CollectionAssert.AreEqual(a.wisps.Select(w => (w.id, w.item, w.fromId, w.toId)), n.wisps.Select(w => (w.id, w.item, w.fromId, w.toId)), "wisps fly on");
            }
            Assert.AreEqual(1, s.areas.Sum(a => a.buildings.Count(b => b.pairIsland != null && b.pairSends)), "the bridge pair stands");
        }

        [Test]
        public void MovedSave_RoundTripsExactly_AndIsNotMovedAgain()
        {
            var cfg = OldGrid.Small();
            var s = Load(V5(Busy()), cfg);
            string j1 = SaveCodec.Serialize(s, Now);
            var t = Load(j1, cfg);
            Assert.IsNull(t.gridMove);
            Assert.AreEqual(j1, SaveCodec.Serialize(t, Now));
        }

        [Test]
        public void V5Save_OnTheSameGrid_StaysAsItWas()
        {
            var S = Busy();
            var s = Load(V5(S), OldGrid.Config());
            Assert.AreEqual(SaveCodec.Serialize(S, Now), SaveCodec.Serialize(s, Now));
        }

        /// <summary>The stamp is missing or nonsense: a pre-v6 save can only be a 93-cell one.</summary>
        [TestCase("")]
        [TestCase("\"gridCells\":null,")]
        [TestCase("\"gridCells\":\"big\",")]
        [TestCase("\"gridCells\":-5,")]
        [TestCase("\"gridCells\":1e12,")]
        public void V5Save_WithABadGridStamp_CountsAs93(string stamp)
        {
            string json = V5(Busy());
            StringAssert.Contains("\"gridCells\":93,", json);
            var good = Load(json, OldGrid.Small());
            var s = Load(json.Replace("\"gridCells\":93,", stamp), OldGrid.Small());
            Assert.AreEqual(SaveCodec.Serialize(good, Now), SaveCodec.Serialize(s, Now));
        }

        [Test]
        public void DamagedPlaces_AreRepaired_NotDropped()
        {
            var S = Busy();
            var c = S.Area("center");
            c.buildings.First(b => b.type == "workbench").row = 1_000_000_000;
            c.buildings.First(b => b.item == "stone").col = -40;
            c.ground.Add(new GroundItem { id = c.nextGroundId++, item = "jade", x = double.NaN, y = 7 });
            c.ground.Add(new GroundItem { id = c.nextGroundId++, item = "jade", x = 1e9, y = -1e9 });
            var s = Load(V5(S), OldGrid.Small());
            CollectionAssert.AreEqual(GridShrinkTests.Owned(S), GridShrinkTests.Owned(s));
            double px = OldGrid.SmallCells * 32;
            Assert.IsTrue(s.Area("center").ground.All(g => g.x >= 0 && g.y >= 0 && g.x <= px && g.y <= px));
        }

        [Test]
        public void BuildingOffTheGrid_OnTheSameGrid_WaitsAndComesBack()
        {
            var cfg = OldGrid.Config();
            var S = Busy();
            var store = S.Area("center").buildings.First(b => b.item == "stone");
            store.row = 5000;
            var s = Load(SaveCodec.Serialize(S, Now), cfg);
            Assert.AreEqual(1, s.parked.Count);
            Assert.AreEqual(Whole(store), Whole(s.parked[0].building));
            var sim = new Simulation(cfg, s, new ManualClock((long)Now), new XorShiftRng(1));
            sim.Boot();
            Assert.AreEqual(0, sim.Parking.Count);
            Assert.AreEqual(1, s.Area("center").buildings.Count(b => b.item == "stone" && b.qty == store.qty && b.row <= 90));
        }

        // ---------------------------------------------------------------- parked buildings

        /// <summary>Only the Center is open and every 3 x 3 spot of it holds a storehouse with its own amount of stone.</summary>
        static string FullCenter(out int stores)
        {
            var sim = GridShrinkTests.Base93(false);
            var a = sim.State.Area("center");
            int k = 0;
            for (int r = 0; r + 3 <= 93; r += 3)
                for (int c = 0; c + 3 <= 93; c += 3)
                    if (sim.World.CanPlaceBuilding("center", r, c, "storehouse"))
                    { a.buildings.Add(new Building { id = a.nextBuildId++, type = "storehouse", row = r, col = c, built = true, item = "stone", qty = 1 + k++ % 200 }); sim.Ctx.Occupancy.BumpEpoch(); }
            stores = k;
            return V5(sim.State);
        }

        [Test]
        public void FullIsland_Waits_ComesBackAfterDemolishAndUnlock_ContentsWhole()
        {
            string json = FullCenter(out int stores);
            var cfg = OldGrid.Small();
            var s = Load(json, cfg);
            var owned = GridShrinkTests.Owned(Load(json, OldGrid.Config()));
            CollectionAssert.AreEqual(owned, GridShrinkTests.Owned(s), "standing + waiting = everything");
            int waiting = s.parked.Count;
            Assert.Greater(waiting, 20); Assert.AreEqual(waiting, s.gridMove.parked);

            var sim = new Simulation(cfg, s, new ManualClock((long)Now), new XorShiftRng(1)) { NoGroundPhysics = true };
            var told = new List<(int n, string area)>();
            sim.Events.ParkedPlaced += (n, area, b) => told.Add((n, area));
            sim.Boot();
            waiting = sim.Parking.Count;                // the boot pass may find a gap; it never loses one
            Assert.Greater(waiting, 20);
            StringAssert.StartsWith(waiting + " buildings wait", sim.Parking.WaitingNotice());

            // saved and loaded while waiting
            var t = Load(SaveCodec.Serialize(s, Now), cfg);
            CollectionAssert.AreEqual(s.parked.Select(p => Whole(p.building)), t.parked.Select(p => Whole(p.building)));
            Assert.AreEqual(SaveCodec.Serialize(s, Now), SaveCodec.Serialize(t, Now));

            // one storehouse goes, one comes back in its place
            told.Clear();
            var gone = s.Area("center").buildings.First(b => b.type == "storehouse" && b.item == "stone" && b.qty > 0 && !b.starter);
            int standing = s.Area("center").buildings.Count;
            string first = Whole(s.parked[0].building);
            Assert.IsTrue(sim.Demolish("center", gone.id));
            Assert.AreEqual(waiting - 1, sim.Parking.Count);
            Assert.AreEqual(standing, s.Area("center").buildings.Count);
            Assert.AreEqual(first, Whole(s.Area("center").buildings.Last()), "whole, as it was");
            CollectionAssert.AreEqual(new[] { (1, "center") }, told);

            // new Islands open: everyone else finds a place
            int all = s.areas.Sum(a => a.buildings.Count) + sim.Parking.Count;
            foreach (var k in cfg.ShrineOrder) sim.Ctx.Progression.OpenRegion(k);
            Assert.AreEqual(0, sim.Parking.Count);
            Assert.IsNull(sim.Parking.WaitingNotice());
            Assert.AreEqual(all, s.areas.Sum(a => a.buildings.Count));
            foreach (var a in s.areas) Assert.AreEqual(a.buildings.Count, a.buildings.Select(b => b.id).Distinct().Count(), "unique ids on " + a.key);
        }

        [Test]
        public void ComingBack_ClearsABushButKeepsItsDrops_AndNeverStandsOnSomething()
        {
            var cfg = OldGrid.Small();
            var sim = SimTestUtil.NewSim(out _, 3, cfg);
            var c = sim.State.Area("center");
            var bush = c.nodes.First(n => n.spawnerKind == "bush");
            bush.pending = new ItemCounts { { "leaves", 2 } };
            int leaves = SimTestUtil.CountGround(c, "leaves");
            sim.State.parked.Add(new ParkedBuilding { area = "center", building = new Building { type = "warding_seal", built = true, item = "wood", qty = 4, row = bush.row, col = bush.col } });
            Assert.AreEqual(1, sim.Parking.Retry());
            var b = c.buildings.Last();
            Assert.AreEqual((bush.row, bush.col, 4), (b.row, b.col, b.qty));
            Assert.IsFalse(c.nodes.Contains(bush));
            Assert.AreEqual(leaves + 2, SimTestUtil.CountGround(c, "leaves"));
            Assert.IsTrue(c.spawnQueue.Any(q => q.kind == "bush"), "a new bush will grow");
            // wants the Altar's place: gets the nearest free one
            var altar = cfg.Altar();
            sim.State.parked.Add(new ParkedBuilding { area = "center", building = new Building { type = "storehouse", built = true, row = altar.r, col = altar.c } });
            Assert.AreEqual(1, sim.Parking.Retry());
            b = c.buildings.Last();
            c.buildings.Remove(b); sim.Ctx.Occupancy.Invalidate();
            Assert.IsNull(sim.World.PlaceReason("center", b.row, b.col, "storehouse"));
        }

        [Test]
        public void WaitingHeavenlyGate_StillCountsAsTheOne_AndReturnsToItsPeak()
        {
            var cfg = OldGrid.Small();
            var sim = SimTestUtil.NewSim(out _, 3, cfg);
            sim.State.quest.idx = cfg.quests.Count; sim.State.dragon.stage = 4;
            sim.State.parked.Add(new ParkedBuilding { area = "celestial", building = new Building { type = "heavenly_gate", built = true, row = 5, col = 28 } });
            Assert.AreEqual(0, sim.Parking.Retry(), "the Peak is closed");
            Assert.AreEqual("Only one Heavenly Gate", sim.World.PlaceReason("celestial", cfg.Rim().r, cfg.Rim().c, "heavenly_gate"));
            sim.Ctx.Progression.OpenRegion("celestial");
            Assert.AreEqual(0, sim.Parking.Count);
            Assert.AreEqual("celestial", sim.BuiltHeavenlyGate().area);
        }

        [Test]
        public void OddWaitingEntries_AreCleaned()
        {
            var cfg = OldGrid.Small();
            var sim = SimTestUtil.NewSim(out _, 3, cfg);
            var P = sim.State.parked;
            P.Add(new ParkedBuilding { area = "atlantis", building = new Building { type = "storehouse", built = true, item = "wood", qty = 5, pairIsland = "mine", pairId = 3 } });
            P.Add(new ParkedBuilding { area = "center", building = new Building { type = "no_such_thing" } });
            P.Add(new ParkedBuilding { area = "center", building = new Building { type = "sky_shrine" } });
            P.Add(new ParkedBuilding { area = "center" });
            var s = Load(SaveCodec.Serialize(sim.State, Now), cfg);
            Assert.AreEqual(1, s.parked.Count);
            Assert.AreEqual(("center", "wood", 5, (string)null), (s.parked[0].area, s.parked[0].building.item, s.parked[0].building.qty, s.parked[0].building.pairIsland));
        }

        // ---------------------------------------------------------------- older schemas, the real save

        /// <summary>A v1 save's refunds (the retired gate) are dropped on the old grid and move along with everything else.</summary>
        [Test]
        public void V1Save_RefundsLandOnTheSmallerIsland()
        {
            var S = Busy();
            var c = S.Area("center");
            c.buildings.Add(new Building { id = c.nextBuildId++, type = SaveCodec.LegacyGateType, row = 40, col = 86, built = true });
            string stamp = "\"schemaVersion\":5", json = V5(S).Replace(stamp, "\"schemaVersion\":1");
            var old = Load(json, OldGrid.Config());
            var s = Load(json, OldGrid.Small());
            CollectionAssert.AreEqual(GridShrinkTests.Owned(old), GridShrinkTests.Owned(s));
            var steel = s.Area("center").ground.Where(g => g.item == "star_steel").ToList();
            Assert.AreEqual(SaveCodec.LegacyGateCost.First(q => q.item == "star_steel").qty, steel.Count);
            Assert.IsTrue(steel.All(g => g.x > 45 * 32 && g.x < OldGrid.SmallCells * 32), "still at the east rim");
        }

        [Test]
        public void FinishedGame_V5File_LoadsThroughTheCodec()
        {
            string json = OldGrid.FixtureText("save-v5-grid93-finished-game.json");
            Assert.AreEqual(5, SaveCodec.PeekSchema(json));
            var old = Load(json, OldGrid.Config());
            var s = Load(json, OldGrid.Small());
            CollectionAssert.AreEqual(GridShrinkTests.Owned(old), GridShrinkTests.Owned(s));
            Assert.AreEqual(Everything(old), Everything(s));
            Assert.AreEqual(GridShrinkTests.Links(old), GridShrinkTests.Links(s));
            Assert.AreEqual(0, s.parked.Count);
            Assert.AreEqual("Your Islands are smaller now. Everything you own moved along.", new Simulation(OldGrid.Small(), s, new ManualClock((long)Now), new XorShiftRng(1)).Parking.MovedNotice());
        }

        [Test]
        public void PeekSchema_ReadsTheStamp()
        {
            Assert.AreEqual(GameState.SchemaVersion, SaveCodec.PeekSchema(SaveCodec.Serialize(Busy())));
            Assert.AreEqual(1, SaveCodec.PeekSchema("{\"areas\":[]}"));
            foreach (var bad in new[] { null, "", "not json", "[1,2]", "{\"a\":" }) Assert.AreEqual(0, SaveCodec.PeekSchema(bad));
        }
    }
}
