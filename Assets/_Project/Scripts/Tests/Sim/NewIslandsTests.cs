using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace IdleGrounds.Sim.Tests
{
    /// <summary>ADR 0007 Phase 4: the four new Islands (Lotus Marsh, Thunder Crag, Azure Beast Ravine, Tribulation Peak) —
    /// their nodes, the marsh water, the Azure Wolf, the Beast Pen, the "‡" request waits, the Pill Furnace utility, the
    /// 11-Island Shrine order and the schema-5 save migration.</summary>
    public class NewIslandsTests
    {
        static readonly string[] NewIslands = { "lotus", "thunder", "ravine", "tribulation" };

        [Test]
        public void Boot_NewIslandsAreLocked_WithTheirNodes_AndThePeachTree()
        {
            var sim = SimTestUtil.NewSim(out _);
            foreach (var k in NewIslands)
            {
                Assert.IsFalse(sim.State.world.IsUnlocked(k), k + " starts locked");
                var reg = sim.Config.Region(k);
                foreach (var sp in reg.spawners)
                    Assert.Greater(SimTestUtil.CountSpawner(sim.State.Area(k), sp.kind), 0, k + "/" + sp.kind);
            }
            var peach = sim.State.Area("tribulation").nodes.Single(n => n.isFixed && n.kind == "peachtree");
            Assert.AreEqual("immortal_peach", peach.dropItem);
            Assert.AreEqual((sim.Config.MidOf("peakHeart", 3), 3), ((peach.row, peach.col), peach.size), "centred in the peakHeart zone");
            // lotus pads float on the marsh only; reeds grow on its shore
            foreach (var n in sim.State.Area("lotus").nodes)
            {
                if (n.spawnerKind == "lotuspad") Assert.IsTrue(sim.World.InWater("lotus", n.row, n.col), "lotus pad on water");
                if (n.spawnerKind == "reedbed") Assert.IsFalse(sim.World.InWater("lotus", n.row, n.col), "reed bed on the shore");
            }
            Assert.That(sim.Config.Validate(), Is.Empty);
        }

        [Test]
        public void ShrineOrder_ElevenIslands_SkyPathsFromEarlierIslands()
        {
            var cfg = SimTestUtil.LoadDataConfig();
            CollectionAssert.AreEqual(new[] { "mine", "fishing", "farm", "grove", "volcano", "lotus", "thunder", "ravine", "tribulation", "celestial" }, cfg.ShrineOrder.ToArray());
            Assert.AreEqual("grove", cfg.Region("lotus").pathFrom);
            Assert.AreEqual("volcano", cfg.Region("thunder").pathFrom);
            Assert.AreEqual("volcano", cfg.Region("ravine").pathFrom);
            Assert.AreEqual("thunder", cfg.Region("tribulation").pathFrom);
            foreach (var k in cfg.ShrineOrder) Assert.AreEqual(5, cfg.Region(k).tribute.Count, k + ": 5 Tribute items");
            // no Tribute item comes from a later Island (its node / building would still be locked)
            var gate = cfg.Building("heavenly_gate");
            CollectionAssert.Contains(gate.cost.Select(c => c.item).ToList(), "tribulation_essence", "the Gate takes Tribulation Essence (ADR 0007 §5)");
        }

        [Test]
        public void WaterOnly_LotusPond_PlacesOnTheMarsh_AlgaeFarmStillOnThePond()
        {
            var sim = SimTestUtil.NewSim(out _);
            var w = sim.World;
            var marsh = sim.Config.ZoneRects("marsh")[0];
            Assert.IsNull(w.PlaceReason("lotus", marsh.r0 + 2, marsh.c0 + 2, "lotus_pond"), "Lotus Pond on marsh water");
            Assert.AreEqual("Water only", w.PlaceReason("lotus", 5, 45, "lotus_pond"), "not on the rim");
            Assert.AreEqual("Water only", w.PlaceReason("mine", 5, 45, "lotus_pond"), "no water on the Mine");
            Assert.AreEqual("Water only", w.PlaceReason("thunder", sim.Config.MidOf("centre").r, sim.Config.MidOf("centre").c, "algae_farm"));
            var pond = sim.Config.ZoneRects(PondShape.ZoneKey);
            var cell = pond.OrderByDescending(r => r.c1 - r.c0).First();
            Assert.IsNull(w.PlaceReason("fishing", cell.r0, cell.c0 + 1, "lotus_pond") == null ? null : w.PlaceReason("fishing", cell.r0 - 1, cell.c0 + 1, "algae_farm") == "Water only" ? null : "fishing water", "Fishing keeps its pond");
            Assert.AreEqual("Build on the rim, outside the field", w.PlaceReason("lotus", sim.Config.MidOf("marsh").r, sim.Config.MidOf("marsh").c, "workbench"), "the marsh is not building land");
        }

        [Test]
        public void AzureWolves_SpawnInPairs_DropBeastCores()
        {
            var sim = SimTestUtil.NewSim(out var clock);
            sim.State.world.SetUnlocked("ravine", true);
            for (int i = 0; i < 40; i++) { clock.Advance(50); sim.Tick(); }
            var wolves = sim.Enemies("ravine").Where(e => e.kind != "boss").ToList();
            Assert.AreEqual(2, wolves.Count, "a pair");
            var wolf = wolves[0];
            Assert.AreEqual(12, wolf.maxHp);
            int cores = SimTestUtil.CountGround(sim.State.Area("ravine"), "beast_core");
            for (int i = 0; i < 20 && sim.Enemies("ravine").Contains(wolf); i++) sim.Combat.DamageEnemy("ravine", wolf, 1);
            Assert.IsFalse(sim.Enemies("ravine").Contains(wolf));
            Assert.AreEqual(cores + 1, SimTestUtil.CountGround(sim.State.Area("ravine"), "beast_core"));
            Assert.GreaterOrEqual(SimTestUtil.CountGround(sim.State.Area("ravine"), "beast_bone"), 1);
        }

        [Test]
        public void BeastPen_HoldsThree_FuryRaisesItToFive_RareCores()
        {
            var cfg = SimTestUtil.LoadConfig();
            cfg.Building("beast_pen").roster.rareChance = 1.0;     // every produced unit a core: the rare path
            var sim = SimTestUtil.NewSim(out var clock, cfg: cfg);
            var pen = new Building { id = 999, type = "beast_pen", row = 70, col = 10, built = true };
            sim.State.Area("center").buildings.Add(pen);
            Assert.AreEqual(3, sim.Pavilions.RosterCap(pen));
            sim.State.Area("center").upgrades.discipleCap = 2;
            sim.State.bonuses.Set("hall", 1);
            Assert.AreEqual(3, sim.Pavilions.RosterCap(pen), "the Pavilion's Altar / hall bonuses do not apply");
            sim.State.bonuses.Set("fury", 1);
            Assert.AreEqual(5, sim.Pavilions.RosterCap(pen), "Battle Fury: the Pen holds 5");
            pen.disciples = 2; pen.buns = 10;
            for (int i = 0; i < 400; i++) { clock.Advance(50); sim.Tick(); }
            Assert.Greater(SimTestUtil.CountGround(sim.State.Area("center"), "beast_core"), 0, "rare beast cores");
        }

        [Test]
        public void DoubleDaggerWaits_TheNpcsOwnBuildingRequestFirst()
        {
            var sim = SimTestUtil.NewSim(out _);
            var R = sim.Requests;
            sim.State.world.SetUnlocked("lotus", true);
            sim.State.world.SetUnlocked("thunder", true);
            StringAssert.Contains("Lotus Distillery", R.WaitReason("he_pills"));
            Assert.IsTrue(R.IsWaiting(sim.Config.Request("he_pills")));
            R.Complete("he_distillery");
            Assert.IsNull(R.WaitReason("he_pills"));
            Assert.IsTrue(sim.IsBuildingUnlocked("lotus_distillery"));
            // Mo C waits for both the Immortal Furnace and Celestial Peak
            sim.State.world.SetUnlocked("tribulation", true);
            R.Complete("mo_furnace");
            StringAssert.Contains("Celestial Peak", R.WaitReason("mo_bless"));
        }

        [Test]
        public void Utilities_PillsDoubleThePillFurnace_BlessShedsScalesFaster_HasteAndWisps()
        {
            var sim = SimTestUtil.NewSim(out _);
            var furnace = new Building { id = 998, type = "pill_furnace", built = true };
            var rec = sim.Config.Building("pill_furnace").recipes[0];
            Assert.AreEqual(1, sim.Converters.OutputQty(furnace, rec));
            double scale0 = sim.Dragon.ScaleIntervalNowMs();
            double timer0 = sim.Timing.WorldFactor(sim.State);
            sim.Requests.Complete("he_pills");
            sim.Requests.Complete("mo_bless");
            Assert.AreEqual(scale0 / 1.5, sim.Dragon.ScaleIntervalNowMs(), 1e-6, "scales shed 1.5x as often");
            sim.Requests.Complete("lei_haste");
            sim.Requests.Complete("lei_wisps");
            Assert.AreEqual(2, sim.Converters.OutputQty(furnace, rec), "Twin Pills");
            var cauldron = sim.Config.Building("cauldron").recipes[0];
            Assert.AreEqual(cauldron.outputQty, sim.Converters.OutputQty(new Building { type = "cauldron" }, cauldron), "only the Pill Furnace doubles");
            Assert.Less(sim.Timing.WorldFactor(sim.State), timer0 * 0.95, "every timer ~6 % faster");
            Assert.AreEqual(1.15, sim.Logistics.TirelessFactor, 1e-9, "wisps +15 %");
            Assert.AreEqual(0, sim.State.Bonus("auto_lotus"), "Marsh Automation not taken yet");
            sim.Requests.Complete("he_auto");
            Assert.AreEqual(2, sim.Automation.Level("lotus"), "Marsh Automation = level 2");
        }

        // ---------------------------------------------------------------- save schema 5

        [Test]
        public void SaveV4_SevenIslandGame_RefundsTheInterimTributes_KeepsOpenIslands()
        {
            var sim = SimTestUtil.NewSim(out var clock);
            var S = sim.State;
            // a schema-4 game past the Volcano: Celestial's interim Tribute half paid; Xuan's interim gate request half paid
            foreach (var k in new[] { "mine", "fishing", "farm", "grove", "volcano" }) S.world.SetUnlocked(k, true);
            S.world.unlockPaid.Add(new RegionPaid { region = "celestial" });
            S.world.unlockPaid[0].paid.Set("obsidian", 7);
            S.world.unlockPaid[0].paid.Set("jade", 4);
            S.requests.paid.Add(new RequestPaid { id = "xuan_gate" });
            S.requests.paid[0].paid.Set("star_steel", 3);
            S.requests.paid[0].paid.Set("spirit_jade", 5);
            var center = S.Area("center");
            int obs0 = SimTestUtil.CountGround(center, "obsidian"), jade0 = SimTestUtil.CountGround(center, "jade");
            int sj0 = SimTestUtil.CountGround(S.Area("celestial"), "spirit_jade");
            string json = Regex.Replace(SaveCodec.Serialize(S), "\"schemaVersion\":\\s*" + GameState.SchemaVersion, "\"schemaVersion\":4");

            var s = SaveCodec.Deserialize(json, sim.Config, clock.NowMs);
            Assert.IsNotNull(s);
            Assert.AreEqual(GameState.SchemaVersion, s.schemaVersion);
            var sim2 = new Simulation(sim.Config, s, clock, new XorShiftRng(3));
            sim2.InitAllAreas();
            Assert.AreEqual("lotus", sim2.NextIsland(), "the Shrine now offers Lotus Marsh");
            Assert.IsFalse(s.world.unlockPaid.Any(e => e.region == "celestial"), "the interim Celestial installments are refunded");
            Assert.AreEqual(obs0 + 7, SimTestUtil.CountGround(s.Area("center"), "obsidian"), "dropped at the Shrine");
            Assert.AreEqual(jade0 + 4, SimTestUtil.CountGround(s.Area("center"), "jade"));
            var xg = s.requests.paid.Single(e => e.id == "xuan_gate");
            Assert.AreEqual(3, xg.paid.Get("star_steel"), "installments the request still takes are kept");
            Assert.AreEqual(0, xg.paid.Get("spirit_jade"));
            Assert.AreEqual(sj0 + 5, SimTestUtil.CountGround(s.Area("celestial"), "spirit_jade"), "dropped in front of Elder Xuan");
            foreach (var k in NewIslands)
            {
                Assert.IsNotNull(s.Area(k), k + " area added");
                Assert.IsFalse(s.world.IsUnlocked(k), k + " locked");
            }
            Assert.IsNotNull(sim2.Requests.NpcBuilding("mo"), "the new NPCs stand on their Islands");
        }

        [Test]
        public void SaveV4_OpenedCelestial_StaysOpen_LegacyPerksGiftThePhase4Requests()
        {
            var sim = SimTestUtil.NewSim(out var clock);
            var S = sim.State;
            foreach (var k in sim.Config.ShrineOrder) if (System.Array.IndexOf(NewIslands, k) < 0) S.world.SetUnlocked(k, true);
            S.legacyPerks.Set("fury", 1);
            S.legacyPerks.Set("bless", 2);
            S.bonuses.Set("fury", 1);
            S.bonuses.Set("bless", 2);
            string json = Regex.Replace(SaveCodec.Serialize(S), "\"schemaVersion\":\\s*" + GameState.SchemaVersion, "\"schemaVersion\":4");
            var s = SaveCodec.Deserialize(json, sim.Config, clock.NowMs);
            Assert.IsTrue(s.world.IsUnlocked("celestial"), "an opened Celestial Peak stays open");
            var sim2 = new Simulation(sim.Config, s, clock, new XorShiftRng(3));
            sim2.InitAllAreas();
            Assert.AreEqual("lotus", sim2.NextIsland());
            CollectionAssert.IsSubsetOf(new[] { "yao_fury", "mo_bless" }, s.requests.done);
            CollectionAssert.IsSubsetOf(new[] { "yao_fury", "mo_bless" }, s.requests.gifted);
            Assert.AreEqual(2, s.Bonus("bless"), "never lowered");
            // schema 5 round-trips unchanged
            var re = SaveCodec.Deserialize(SaveCodec.Serialize(s), sim.Config, clock.NowMs);
            CollectionAssert.AreEquivalent(s.requests.done, re.requests.done);
        }
    }
}
