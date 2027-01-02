using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace IdleGrounds.Sim.Tests
{
    /// <summary>ADR 0007 Phase 2: the Sky-Bridge Shrine, Tributes in a fixed order, Sky Path sources, save schema 3.</summary>
    public class ShrineTests
    {
        static readonly string[] Order = { "mine", "fishing", "farm", "grove", "volcano", "lotus", "thunder", "ravine", "tribulation", "celestial" };

        static Building Shrine(Simulation sim) => sim.Shrine.Building();

        static (double x, double y) ShrineCentre(Simulation sim)
        {
            var b = Shrine(sim);
            var (w, h) = sim.Config.BuildingSize(b.type);
            double cell = sim.Config.grid.cell;
            return ((b.col + w / 2.0) * cell, (b.row + h / 2.0) * cell);
        }

        static void Give(Simulation sim, ItemCounts items) { foreach (var e in items) sim.Hand.Add(e.item, e.qty); }

        [Test]
        public void NewGame_ShrineStandsAtItsAnchor_Indestructible_ClearOfTheSpiritTree()
        {
            var sim = SimTestUtil.NewSim(out _);
            var b = Shrine(sim);
            Assert.IsNotNull(b);
            Assert.AreEqual((sim.Config.balance.shrine.row, sim.Config.balance.shrine.col, true), (b.row, b.col, b.built));
            Assert.AreEqual(1, sim.State.Area("center").buildings.Count(x => x.type == "sky_shrine"));
            Assert.IsTrue(sim.Config.Building("sky_shrine").indestructible);
            var tree = SimTestUtil.FirstOfKind(sim.State.Area("center"), "spirittree");
            Assert.IsNotNull(tree);
            Assert.GreaterOrEqual(tree.row, b.row + 5, "the Spirit Tree stands below the Shrine");
            // idempotent boot: no second Shrine
            sim.InitAllAreas();
            Assert.AreEqual(1, sim.State.Area("center").buildings.Count(x => x.type == "sky_shrine"));
        }

        [Test]
        public void Order_IsFixed_OnlyTheNextIslandCanBePaid()
        {
            var sim = SimTestUtil.NewSim(out _);
            sim.State.handCap = 5000;
            CollectionAssert.AreEqual(Order, sim.Config.ShrineOrder.ToArray());
            Assert.AreEqual("mine", sim.NextIsland());
            Give(sim, sim.AreaUnlockCost("farm"));
            Assert.AreEqual(UnlockResultKind.Refused, sim.UnlockArea("farm").kind, "the Farm waits for the Mine and Fishing");
            Assert.IsFalse(sim.State.world.IsUnlocked("farm"));

            var opened = new List<string>();
            sim.Events.RegionUnlocked += k => opened.Add(k);
            foreach (var k in Order)
            {
                Assert.AreEqual(k, sim.NextIsland());
                Give(sim, sim.AreaUnlockCost(k));
                Assert.AreEqual(UnlockResultKind.Unlocked, sim.UnlockArea(k).kind, k);
            }
            CollectionAssert.AreEqual(Order, opened);
            Assert.IsNull(sim.NextIsland());
            Assert.IsEmpty(sim.State.world.unlockPaid);
        }

        [Test]
        public void RightClickFeeding_PaysTheNextTribute_ItemByItem_ThenOpensIt()
        {
            var sim = SimTestUtil.NewSim(out _);
            var S = sim.State;
            S.handCap = 500;
            int sfx = 0; string opened = null;
            sim.Events.SoundRequested += (n, a) => { if (n == "unlock") sfx++; };
            sim.Events.RegionUnlocked += k => opened = k;
            var (x, y) = ShrineCentre(sim);
            var need = sim.AreaUnlockCost("mine");
            Assert.AreEqual(5, need.Count, "a Tribute is 5 different items");

            // an unrelated front stack is swapped for a needed one, nothing paid
            sim.Hand.Add("iron_ore", 3);
            sim.Hand.Add("wood", 2);
            sim.Hand.MoveToFront("iron_ore");
            var r = sim.DropFromHand("center", x, y);
            Assert.AreEqual(DropResultKind.Reordered, r.kind);
            Assert.AreEqual("wood", r.item);
            Assert.AreEqual(0, sim.UnlockPaid("mine").Get("wood"));

            r = sim.DropFromHand("center", x, y);
            Assert.AreEqual((DropResultKind.Fed, "wood"), (r.kind, r.item));
            Assert.AreEqual(1, sim.UnlockPaid("mine").Get("wood"));
            Assert.AreEqual(1, sim.Hand.Count("wood"));
            Assert.AreEqual(3, sim.Hand.Count("iron_ore"), "iron ore is not part of the Mine Tribute");

            // pay the rest press by press
            sim.Hand.Take("iron_ore", 3);
            var rem = sim.UnlockRemaining("mine");
            Give(sim, rem);
            int presses = 0, fed = 0;
            while (!S.world.IsUnlocked("mine") && presses < 500)
            {
                var d = sim.DropFromHand("center", x, y);
                if (d?.kind == DropResultKind.Fed) fed++;
                presses++;
            }
            Assert.IsTrue(S.world.IsUnlocked("mine"));
            Assert.AreEqual(need.entries.Sum(e => e.qty) - 1, fed, "one item per feeding press");
            Assert.LessOrEqual(presses, fed + need.Count, "plus at most one stack swap per item kind");
            Assert.AreEqual(("mine", 1), (opened, sfx));
            Assert.IsFalse(S.world.unlockPaid.Any(e => e.region == "mine"));
            Assert.AreEqual("fishing", sim.NextIsland());
            // nothing of the Fishing Tribute in hand: the press is handled, nothing happens
            Assert.IsNull(sim.DropFromHand("center", x, y));
        }

        [Test]
        public void IslandsOpenedOutOfOrder_StayOpen_TheShrineOffersTheFirstLockedOne()
        {
            var sim = SimTestUtil.NewSim(out _);
            sim.State.world.SetUnlocked("farm", true);
            sim.State.world.SetUnlocked("mine", true);
            Assert.AreEqual("fishing", sim.NextIsland());
            sim.State.world.SetUnlocked("fishing", true);
            Assert.AreEqual("grove", sim.NextIsland());
        }

        [Test]
        public void SkyPaths_StartAtAnEarlierIsland_OrTheShrine()
        {
            var cfg = SimTestUtil.LoadDataConfig();
            CollectionAssert.IsEmpty(cfg.Validate());
            foreach (var k in cfg.ShrineOrder)
            {
                string from = cfg.Region(k).pathFrom;
                if (from == ShrineDef.PathFromShrine) { Assert.AreEqual("celestial", k); continue; }
                Assert.Less(cfg.Region(from).tributeOrder, cfg.Region(k).tributeOrder, k + " from " + from);
            }
            foreach (var k in cfg.ShrineOrder)
                foreach (var t in cfg.Region(k).tribute)
                    Assert.IsNotNull(cfg.Item(t.item), k + " Tribute item " + t.item);
        }

        [Test]
        public void QuestExplore_PointsAtTheShrine_WithTheMineTribute()
        {
            var sim = SimTestUtil.NewSim(out _);
            sim.State.quest.idx = sim.Config.QuestIndex("explore");
            var t = sim.Ctx.Progression.Target();
            Assert.IsNotNull(t);
            Assert.AreEqual(("center", "shrine"), (t.area, t.kind));
            Assert.AreSame(Shrine(sim), t.building);
            StringAssert.Contains("Sky-Bridge Shrine", sim.QuestHint());
            StringAssert.Contains("Mine Tribute", sim.QuestHint());

            // the waters quest while the Mine is still locked: the Mine comes first
            sim.State.quest.idx = sim.Config.QuestIndex("waters");
            StringAssert.StartsWith("The Mine comes first.", sim.QuestHint());
        }

        [Test]
        public void Milestone_OpenIsland_IsTheShrinesNextTribute()
        {
            var sim = SimTestUtil.NewSim(out _);
            sim.State.dragon.stage = sim.Config.dragonStages.Count;      // past the dragon line
            sim.State.world.SetUnlocked("mine", true);
            var m = sim.Ctx.Progression.Milestone();
            Assert.AreEqual(MilestoneKind.OpenIsland, m.kind);
            Assert.AreEqual("fishing", m.island);
            CollectionAssert.AreEquivalent(sim.AreaUnlockCost("fishing").entries.Select(e => e.item), m.needs.Select(n => n.item));
        }

        // ---------------------------------------------------------------- save schema 3

        static string AsV2(string json) => Regex.Replace(json, "\"schemaVersion\":\\s*" + GameState.SchemaVersion, "\"schemaVersion\":2");

        [Test]
        public void SaveV2_GetsTheShrine_NudgesBlockers_KeepsNextTributeInstallments_RefundsTheRest()
        {
            var sim = SimTestUtil.NewSim(out var clock);
            var S = sim.State;
            var center = S.Area("center");
            // an old save: no Shrine; a Storehouse and a bush where it must stand; stele installments on two Islands;
            // the Farm opened first (old any-order unlocks)
            int sr = sim.Config.balance.shrine.row, sc = sim.Config.balance.shrine.col;
            center.buildings.RemoveAll(b => b.type == "sky_shrine");
            int shId = center.nextBuildId++;
            center.buildings.Add(new Building { id = shId, type = "storehouse", row = sr + 1, col = sc + 1, built = true });
            center.nodes.Add(new Node { id = center.nextNodeId++, row = sr + 2, col = sc + 3, size = 1, kind = "bush", spawnerKind = "bush", tier = 1 });
            S.world.SetUnlocked("farm", true);
            int mineWood = sim.Config.Region("mine").tribute.First(t => t.item == "wood").qty;
            S.world.unlockPaid.Add(new RegionPaid { region = "mine" });
            S.world.unlockPaid[0].paid.Set("wood", mineWood + 7);       // stele cost was bigger than the Tribute
            S.world.unlockPaid[0].paid.Set("algae", 4);                 // not in the Mine Tribute
            S.world.unlockPaid.Add(new RegionPaid { region = "grove" });
            S.world.unlockPaid[1].paid.Set("wood", 30);
            int groundWood = SimTestUtil.CountGround(center, "wood"), groundAlgae = SimTestUtil.CountGround(center, "algae");
            string json = AsV2(SaveCodec.Serialize(S));
            StringAssert.Contains("\"schemaVersion\":2", json.Replace(" ", ""));

            var loaded = SaveCodec.Deserialize(json, sim.Config, clock.NowMs);
            Assert.IsNotNull(loaded);
            Assert.AreEqual(GameState.SchemaVersion, loaded.schemaVersion);
            var sim2 = new Simulation(sim.Config, loaded, clock, new XorShiftRng(7));
            sim2.InitAllAreas();
            var c2 = loaded.Area("center");

            var shrine = sim2.Shrine.Building();
            Assert.IsNotNull(shrine, "the Shrine is inserted");
            Assert.AreEqual((sr, sc), (shrine.row, shrine.col));
            var sh = c2.buildings.Single(b => b.id == shId);
            var (sw, shh) = sim.Config.BuildingSize("storehouse");
            bool overlaps = sh.row < sr + 5 && sh.row + shh > sr && sh.col < sc + 5 && sh.col + sw > sc;
            Assert.IsFalse(overlaps, "the Storehouse is nudged off the Shrine");
            Assert.IsFalse(c2.nodes.Any(n => !n.isFixed && n.row >= sr && n.row < sr + 5 && n.col >= sc && n.col < sc + 5), "loose nodes cleared");

            Assert.IsTrue(loaded.world.IsUnlocked("farm"), "Islands opened out of order stay open");
            Assert.AreEqual("mine", sim2.NextIsland());
            Assert.AreEqual(mineWood, sim2.UnlockPaid("mine").Get("wood"), "capped at the Tribute");
            Assert.AreEqual(0, sim2.UnlockPaid("mine").Get("algae"));
            Assert.IsFalse(loaded.world.unlockPaid.Any(e => e.region == "grove"), "other Islands' installments refunded");
            Assert.AreEqual(groundWood + 7 + 30, SimTestUtil.CountGround(c2, "wood"), "excess + other Islands drop as ground items");
            Assert.AreEqual(groundAlgae + 4, SimTestUtil.CountGround(c2, "algae"));

            // the migration runs once: a schema-3 save round-trips unchanged
            string again = SaveCodec.Serialize(loaded);
            var re = SaveCodec.Deserialize(again, sim.Config, clock.NowMs);
            Assert.AreEqual(SimTestUtil.CountGround(c2, "wood"), SimTestUtil.CountGround(re.Area("center"), "wood"));
            Assert.AreEqual(mineWood, re.world.unlockPaid.Single(e => e.region == "mine").paid.Get("wood"));
        }
    }
}
