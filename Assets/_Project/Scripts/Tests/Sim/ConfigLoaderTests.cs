using System.Collections.Generic;
using System.Linq;
using IdleGrounds.Sim;
using NUnit.Framework;

namespace IdleGrounds.Sim.Tests
{
    public class ConfigLoaderTests
    {
        [Test]
        public void LoadsGameData_AndValidatesClean()
        {
            var cfg = SimTestUtil.LoadConfig();
            var errs = cfg.Validate();
            Assert.That(errs, Is.Empty, string.Join("\n", errs));
        }

        [Test]
        public void Counts_MatchDataJs()
        {
            var cfg = SimTestUtil.LoadConfig();
            Assert.AreEqual(58, cfg.items.Count, "items (+ 12 of the ADR 0007 Phase 4 Islands)");
            Assert.AreEqual(11, cfg.regions.Count, "regions");
            Assert.AreEqual(58, cfg.buildings.Count, "buildings (26 of data.js + Spirit Bridge, ADR 0003 + Sky-Bridge Shrine, ADR 0007 + 11 requester NPCs and 13 request rewards, ADR 0007 §4 + 6 revealed by the Phase 4 Islands)");
            Assert.AreEqual(40, cfg.buildings.Sum(b => b.recipes.Count), "recipes (+ Blast Forge, Elixir Still, Essence Well; Phase 4: Reed Press 2, Thunder Forge 2, Soul Refinery, Tribulation Array, Lotus Distillery 2, Immortal Furnace)");
            Assert.AreEqual(11, cfg.Requesters.Count, "requesters on the 11 Islands");
            Assert.AreEqual(33, cfg.RequestCount, "requests");
            Assert.AreEqual(17, cfg.quests.Count, "quests");
            Assert.AreEqual(19, cfg.upgradeTree.Count, "upgrade nodes");
            Assert.AreEqual(4, cfg.dragonStages.Count, "dragon stages");
            Assert.AreEqual(4, cfg.dragonBuffs.Count, "dragon buffs");
            Assert.AreEqual(41, cfg.reveal.Count, "reveal rules (+ spirit_bridge, + 13 request rewards, + 6 Phase 4 Island buildings)");
            // the 4 Phase 4 Islands are appended: the older region order (and every RNG stream that follows it) is unchanged
            CollectionAssert.AreEqual(new[] { "center", "farm", "mine", "fishing", "volcano", "grove", "celestial", "lotus", "thunder", "ravine", "tribulation" },
                cfg.regions.Select(r => r.key).ToArray());
        }

        [Test]
        public void Scalars_AndFuelOrder()
        {
            var cfg = SimTestUtil.LoadConfig();
            Assert.AreEqual(20, cfg.balance.handCap);
            Assert.AreEqual(6, cfg.balance.fuelSlots);
            Assert.AreEqual(3, cfg.balance.questChain);
            Assert.AreEqual(55, cfg.balance.versionNum);
            CollectionAssert.AreEqual(new[] { 2, 6, 20 }, cfg.balance.automationClicks);
            Assert.IsFalse(SimTestUtil.LoadDataConfig().test.enabled, "ADR 0004: the data ships with TEST off");
            Assert.IsTrue(cfg.test.enabled, "unit tests pin TEST scaling");
            Assert.AreEqual(0.2, cfg.test.timeScale, 1e-12);
            Assert.AreEqual(0.5, cfg.test.costScale, 1e-12);
            CollectionAssert.AreEqual(new[] { "wood", "bamboo", "charcoal", "firestone", "thunderwood" }, cfg.FuelKeys.ToArray());
            Assert.AreEqual(60000, cfg.FuelMs("firestone"));
            Assert.AreEqual(32, cfg.grid.cell);
            Assert.AreEqual(GridDef.ShippedCells, cfg.grid.cells, "the compile-time constant (Island.Cells, editor builders) says what the data says");
        }

        [Test]
        public void Regions_WorldAndContent()
        {
            var cfg = SimTestUtil.LoadConfig();
            var c = cfg.Region("center");
            Assert.AreEqual((1, 0), (c.rx, c.ry));
            Assert.IsEmpty(c.tribute);
            Assert.AreEqual(0, c.tributeOrder);
            CollectionAssert.AreEqual(new[] { "corners", "midTop" }, c.noBuild);
            Assert.AreEqual("bush", c.spawners[0].kind);
            Assert.IsFalse(c.spawners[0].scaleWithArea);
            Assert.AreEqual(6, c.spawners[0].spacing);
            Assert.AreEqual(NodeInteraction.Chop, c.spawners[0].interaction);
            Assert.AreEqual(2, c.fixtures.Count);
            Assert.AreEqual(2, c.fixtures[1].dropMin);
            Assert.IsTrue(c.fixtures[1].autoTap);
            Assert.AreEqual("quarry", c.generators[1].upgrade);
            Assert.AreEqual(0.08, c.generators[1].rareDrop.chance, 1e-12);
            Assert.IsTrue(c.enemies.enabled);
            Assert.IsTrue(c.enemies.baitSpawn.enabled);
            Assert.AreEqual(8, c.enemies.baitSpawn.hp);

            var grove = cfg.Region("grove");
            CollectionAssert.AreEqual(new[] { "wheat", "flour", "cloth", "rope", "glass" }, grove.tribute.Select(q => q.item).ToArray());
            Assert.AreEqual(("fishing", 4), (grove.pathFrom, grove.tributeOrder));
            CollectionAssert.AreEqual(new[] { "mine", "fishing", "farm", "grove", "volcano", "lotus", "thunder", "ravine", "tribulation", "celestial" }, cfg.ShrineOrder.ToArray());
            // Phase 4: Celestial Peak's real Tribute (the interim 7-Island one is gone), water zones, the Azure Wolf
            CollectionAssert.AreEqual(new[] { "immortal_peach", "tribulation_essence", "talisman", "soul_lamp", "spirit_stone" }, cfg.Region("celestial").tribute.Select(q => q.item).ToArray());
            Assert.AreEqual(("pond", "marsh"), (cfg.Region("fishing").waterZone, cfg.Region("lotus").waterZone));
            var ravine = cfg.Region("ravine");
            Assert.AreEqual(("Azure Wolf", 12, 2), (ravine.enemies.name, ravine.enemies.hp, ravine.enemies.cap));
            CollectionAssert.AreEqual(new[] { "beast_bone", "beast_core" }, ravine.enemies.drops.Select(x => x.item).ToArray());
            Assert.AreEqual(("thunder", 9), (cfg.Region("tribulation").pathFrom, cfg.Region("tribulation").tributeOrder));
            Assert.AreEqual(("sky_shrine", "center", 44, 1), (cfg.balance.shrine.building, cfg.balance.shrine.area, cfg.balance.shrine.col, cfg.balance.shrine.row));
            Assert.AreEqual(ShrineDef.PathFromShrine, cfg.Region("celestial").pathFrom);
            CollectionAssert.AreEqual(new[] { "centre" }, cfg.Region("mine").noBuild);
            Assert.AreEqual(3, cfg.Region("fishing").surfaceWindow);
            var mine = cfg.Region("mine");
            Assert.IsTrue(mine.spawners[0].useTiers);
            Assert.AreEqual(2, mine.tiers[0].hits);
            Assert.AreEqual(3, mine.tiers[0].drops[0].max);
            Assert.IsTrue(mine.spawners[0].scaleWithArea);
        }

        [Test]
        public void Buildings_Shapes()
        {
            var cfg = SimTestUtil.LoadConfig();
            var kiln = cfg.Building("kiln");
            Assert.AreEqual((3, 5), (kiln.sizeW, kiln.sizeH));
            Assert.IsTrue(kiln.fuel);
            Assert.AreEqual(3, kiln.recipes.Count);
            Assert.AreEqual(-1, kiln.stageUnlock);
            Assert.AreEqual(1, cfg.Building("forge").stageUnlock);
            Assert.AreEqual((3, 3), cfg.BuildingSize("workbench"));
            Assert.AreEqual(200, cfg.Building("storehouse").cap);
            Assert.IsTrue(cfg.Building("gathering_stone").gather.enabled);
            Assert.AreEqual(60, cfg.Building("gathering_stone").gather.cap);
            var pav = cfg.Building("meditation_pavilion").roster;
            Assert.IsTrue(pav.enabled);
            CollectionAssert.AreEqual(new[] { "spirit_buns", "spirit_wine" }, pav.foodValues.Select(f => f.item).ToArray());
            Assert.IsTrue(cfg.Building("algae_farm").waterOnly);
            Assert.AreEqual(24, cfg.Building("algae_farm").gen.cap);
            Assert.IsTrue(cfg.Building("heavenly_gate").ending, "ADR 0007: the Heavenly Gate ends the game");
            Assert.AreEqual("celestial", cfg.Building("heavenly_gate").onlyArea);
            Assert.IsNull(cfg.Building("ascension_gate"), "ascension removed");
            Assert.IsTrue(cfg.Building("center").indestructible);
            var bench = cfg.Building("workbench").recipes[1];
            CollectionAssert.AreEqual(new[] { "plank", "iron_bar" }, bench.inputs.Select(i => i.item).ToArray());
        }

        [Test]
        public void QuestGoals_Translated()
        {
            var cfg = SimTestUtil.LoadConfig();
            QuestDef Q(string id) => cfg.quests.First(q => q.id == id);
            Assert.AreEqual(QuestGoalKind.HandCount, Q("wood").goalKind);
            Assert.AreEqual("wood", Q("wood").goalItem);
            Assert.AreEqual(5, Q("wood").goalNeed);
            Assert.AreEqual(QuestGoalKind.DragonStageAtLeast, Q("dragon2").goalKind);
            Assert.AreEqual(2, Q("dragon2").goalStage);
            Assert.AreEqual(QuestGoalKind.StatAtLeast, Q("fox").goalKind);
            Assert.AreEqual("foxKills", Q("fox").goalStat);
            Assert.AreEqual(QuestGoalKind.AnyRegionUnlocked, Q("explore").goalKind);
            CollectionAssert.AreEqual(new[] { "mine" }, Q("explore").goalRegions);
            CollectionAssert.AreEqual(new[] { "fishing" }, Q("waters").goalRegions);
            Assert.AreEqual(QuestGoalKind.DragonTributeItem, Q("iron").goalKind);
            Assert.AreEqual(2, Q("iron").goalStage);
            Assert.AreEqual("iron_bar", Q("iron").goalItem);
            Assert.AreEqual(QuestGoalKind.HandCountCapped, Q("weaver").goalKind);
            Assert.AreEqual(8, Q("weaver").goalNeed);
            CollectionAssert.AreEqual(new[] { "rope:2", "cloth:6" }, Q("weaver").goalItems.Select(i => i.ToString()).ToArray());
            Assert.AreEqual("disciplesRecruited", Q("cultivate").goalStat);
            CollectionAssert.AreEqual(new[] { "wood" }, Q("upgrade").rewardItems.Select(i => i.item).ToArray());
            Assert.AreEqual("spirittree", Q("wood").target.id);
            foreach (var q in cfg.quests) Assert.AreNotEqual(QuestGoalKind.Unknown, q.goalKind, q.id);
        }

        [Test]
        public void Zones_MatchSpec()
        {
            var cfg = SimTestUtil.LoadConfig();
            var expect = new Dictionary<string, string>
            {
                { "cornerTL", "0..24,0..24" }, { "cornerTR", "0..24,68..92" }, { "cornerBL", "68..92,0..24" },
                { "cornerBR", "68..92,68..92" }, { "centre", "25..67,25..67" }, { "midTop", "0..24,25..67" },
                { "midLeft", "25..67,0..24" }, { "clayField", "76..84,76..84" }, { "quarryField", "76..84,8..16" },
                { "springField", "8..16,8..16" }, { "woodField", "12..20,40..48" }, { "sandField", "42..50,14..22" },
            };
            foreach (var kv in expect)
            {
                var rects = cfg.ZoneRects(kv.Key);
                Assert.AreEqual(1, rects.Count, kv.Key);
                Assert.AreEqual(kv.Value, rects[0].ToString(), kv.Key);
            }
            var corners = cfg.ZoneRects("corners").Select(r => r.ToString()).ToArray();
            CollectionAssert.AreEqual(new[] { "0..24,0..24", "0..24,68..92", "68..92,0..24", "68..92,68..92" }, corners);
        }

        /// <summary>Where the shipped layout puts things: the one table of literal cells (other tests derive theirs from the config).</summary>
        [Test]
        public void ShippedLayout_Landmarks()
        {
            var sim = SimTestUtil.NewSim(out _);
            (int, int) B(string area, string type) { var b = sim.State.Area(area).buildings.First(x => x.type == type); return (b.row, b.col); }
            (int, int) N(string area, string kind) { var n = sim.State.Area(area).nodes.First(x => x.kind == kind); return (n.row, n.col); }
            (int, int) I(string key) { var r = sim.Config.Region(key); return (r.islandCol, r.islandRow); }
            Assert.AreEqual(93, sim.Ctx.N);
            Assert.AreEqual(15, sim.Nodes.AreaScale(), "node count factor of the big fields");
            Assert.AreEqual((44, 44), B("center", "center"));
            Assert.AreEqual((10, 10), B("center", "dragon"));
            Assert.AreEqual((1, 44), B("center", "sky_shrine"));
            Assert.AreEqual((79, 11), N("center", "quarry"));
            Assert.AreEqual((10, 44), N("center", "spirittree"));
            Assert.AreEqual((11, 11), N("fishing", "spring"));
            Assert.AreEqual((45, 45), N("tribulation", "peachtree"));
            Assert.AreEqual(((123, 0), (249, 4), (125, -128)), (I("center"), I("mine"), I("celestial")));
        }

        [Test]
        public void Validate_ReportsUnknownItems()
        {
            var cfg = SimTestUtil.LoadConfig();
            cfg.buildings[2].cost.Add(new ItemQty("unobtainium", 1));
            cfg.regions[0].spawners[0].drops.Add(new DropSpec("nope", 1, 1));
            var errs = cfg.Validate();
            Assert.IsTrue(errs.Any(e => e.Contains("unobtainium")));
            Assert.IsTrue(errs.Any(e => e.Contains("'nope'")));
        }

        [Test]
        public void MiniJson_PreservesKeyOrder_AndParsesValues()
        {
            var o = (JsonObject)MiniJson.Parse("{\"b\":1,\"a\":[true,null,\"x\\u0041\"],\"c\":-2.5e1}");
            CollectionAssert.AreEqual(new[] { "b", "a", "c" }, o.Keys.ToArray());
            Assert.AreEqual(1.0, o["b"]);
            var a = (List<object>)o["a"];
            Assert.AreEqual(true, a[0]);
            Assert.IsNull(a[1]);
            Assert.AreEqual("xA", a[2]);
            Assert.AreEqual(-25.0, o["c"]);
        }
    }
}
