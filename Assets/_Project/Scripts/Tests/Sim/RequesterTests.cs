using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace IdleGrounds.Sim.Tests
{
    /// <summary>ADR 0007 Phase 3: requester NPCs on the 7 built Islands (21 requests): placement, picking, installments,
    /// rewards (buildings + utility bonuses), save round-trip and the schema-4 perk gift.</summary>
    public class RequesterTests
    {
        static readonly string[] Npcs = { "lin", "kang", "jiang", "tian", "qingyun", "ouyang", "he", "lei", "yao", "mo", "xuan" };

        static (double x, double y) Centre(Simulation sim, Building b)
        {
            var (w, h) = sim.Config.BuildingSize(b.type);
            double cell = sim.Config.grid.cell;
            return ((b.col + w / 2.0) * cell, (b.row + h / 2.0) * cell);
        }

        /// <summary>Right-click the NPC until the hand stops feeding (each press feeds one item or reorders the hand).</summary>
        static int FeedAll(Simulation sim, string npc)
        {
            var d = sim.Config.Requester(npc);
            var b = sim.Requests.NpcBuilding(npc);
            var (x, y) = Centre(sim, b);
            int fed = 0;
            for (int guard = 0; guard < 2000; guard++)
            {
                var r = sim.DropFromHand(d.area, x, y, true);
                if (r == null) break;
                if (r.kind == DropResultKind.Fed) fed++;
            }
            return fed;
        }

        static void Give(Simulation sim, ItemCounts items) { foreach (var e in items) sim.Hand.Add(e.item, e.qty); }

        [Test]
        public void Data_ElevenNpcs_ThreeRequestsEach_EveryRewardKnown()
        {
            var cfg = SimTestUtil.LoadDataConfig();
            CollectionAssert.AreEqual(Npcs, cfg.Requesters.Select(r => r.id).ToArray());
            Assert.AreEqual(33, cfg.RequestCount);
            foreach (var r in cfg.Requesters)
            {
                Assert.AreEqual(3, r.requests.Count, r.id);
                Assert.IsTrue(cfg.Building(r.building).requester && cfg.Building(r.building).indestructible, r.id);
                foreach (var q in r.requests)
                {
                    Assert.IsTrue(q.reward.reveal.Count + q.reward.bonus.Count > 0, q.id);
                    Assert.IsFalse(string.IsNullOrEmpty(q.name), q.id + " name");
                    foreach (var b in q.reward.reveal)
                        Assert.IsTrue(cfg.reveal.Any(rr => rr.building == b && rr.any.Any(c => c.kind == RevealKind.Request && c.key == q.id)), b + " revealed by " + q.id);
                }
            }
            // 13 buildings + 20 utilities (ADR 0007 §4, all 11 Islands)
            Assert.AreEqual(13, cfg.Requesters.SelectMany(r => r.requests).Count(q => q.reward.reveal.Count > 0));
            Assert.AreEqual(20, cfg.Requesters.SelectMany(r => r.requests).Count(q => q.reward.bonus.Count > 0));
            Assert.That(cfg.Validate(), Is.Empty);
        }

        [Test]
        public void Boot_EveryNpcStandsOnItsIsland_Once_Indestructible_OnFreeLand()
        {
            var sim = SimTestUtil.NewSim(out _);
            foreach (var id in Npcs)
            {
                var d = sim.Config.Requester(id);
                var b = sim.Requests.NpcBuilding(id);
                Assert.IsNotNull(b, id);
                Assert.IsTrue(b.built, id);
                Assert.AreEqual(1, sim.State.Area(d.area).buildings.Count(x => x.type == d.building), id);
                Assert.IsFalse(sim.Demolish(d.area, b.id), id + " is indestructible");
                var (w, h) = sim.Config.BuildingSize(b.type);
                for (int r = b.row; r < b.row + h; r++)
                    for (int c = b.col; c < b.col + w; c++)
                    {
                        Assert.IsFalse(sim.World.InNoBuild(d.area, r, c), id + " on buildable land");
                        Assert.IsFalse(sim.State.Area(d.area).nodes.Any(n => !n.deco && r >= n.row && r < n.row + System.Math.Max(1, n.size) && c >= n.col && c < n.col + System.Math.Max(1, n.size)), id + " no node under it");
                    }
            }
            sim.InitAllAreas();
            foreach (var id in Npcs)
            {
                var d = sim.Config.Requester(id);
                Assert.AreEqual(1, sim.State.Area(d.area).buildings.Count(x => x.type == d.building), id + " idempotent");
            }
            Assert.IsFalse(sim.IsBuildingUnlocked("npc_kang"), "NPCs are never in the build list");
        }

        [Test]
        public void Feed_PaysThePickedRequest_InInstallments_SwitchingKeepsThem()
        {
            var sim = SimTestUtil.NewSim(out _);
            var R = sim.Requests;
            Assert.AreEqual("lin_nursery", R.Picked("lin"), "first open card by default");
            sim.Hand.Add("wood", 5);
            Assert.AreEqual(5, FeedAll(sim, "lin"));
            Assert.AreEqual(5, R.Paid("lin_nursery").Get("wood"));
            // pick the snare card: its installments start from zero, the nursery's are kept
            Assert.IsTrue(R.Pick("lin_snare"));
            sim.Hand.Add("stone", 4);
            Assert.AreEqual(4, FeedAll(sim, "lin"));
            Assert.AreEqual(4, R.Paid("lin_snare").Get("stone"));
            Assert.AreEqual(5, R.Paid("lin_nursery").Get("wood"));
            // the picked card takes no wood: the next open card that does (the nursery) is fed and becomes the pick
            sim.Hand.Add("wood", 2);
            Assert.AreEqual(2, FeedAll(sim, "lin"));
            Assert.AreEqual(7, R.Paid("lin_nursery").Get("wood"));
            Assert.AreEqual("lin_nursery", R.Picked("lin"));
            Assert.IsFalse(R.Pick("kang_shaft") && R.Picked("lin") == "kang_shaft", "a pick belongs to its own NPC");
            Assert.IsFalse(R.Pick("nope"));
        }

        [Test]
        public void BuildingReward_RevealsTheBuilding_OnlyAfterTheRequest()
        {
            var sim = SimTestUtil.NewSim(out _);
            var R = sim.Requests;
            Assert.IsFalse(sim.IsBuildingUnlocked("bamboo_nursery"));
            StringAssert.Contains("Steward Lin", sim.Buildings.UnlockReason("bamboo_nursery"));
            string done = null;
            sim.Events.RequestFulfilled += (n, id) => done = n + "/" + id;
            for (int guard = 0; guard < 20 && !R.IsDone("lin_nursery"); guard++)
            {
                Give(sim, R.Remaining("lin_nursery"));     // the hand holds 20: pay in installments
                FeedAll(sim, "lin");
            }
            Assert.IsTrue(R.IsDone("lin_nursery"));
            Assert.AreEqual("lin/lin_nursery", done);
            Assert.IsTrue(sim.IsBuildingUnlocked("bamboo_nursery"));
            Assert.AreEqual(0, R.Remaining("lin_nursery").Count);
            Assert.AreEqual(0, sim.State.requests.paid.Count, "installments cleared");
            Assert.AreEqual("lin_snare", R.Picked("lin"), "a finished card is skipped");
            Assert.AreEqual(1, R.DoneCount());
        }

        [Test]
        public void UtilityRewards_RaiseBonuses_AndTheSystemsReadThem()
        {
            var sim = SimTestUtil.NewSim(out _);
            var R = sim.Requests;
            int cap0 = sim.Hand.Cap(), store0 = sim.Hand.StorehouseCap();
            R.Complete("lin_stores");
            Assert.AreEqual(cap0 + HandSystem.HandsPerBonus, sim.Hand.Cap(), "+5 carry");
            Assert.AreEqual(store0 + store0 / 2, sim.Hand.StorehouseCap(), "Storehouses +50 %");
            // Island automation utility: level 2 on that Island even without the Altar upgrade
            Assert.AreEqual(0, sim.Ctx.Automation.Level("fishing"));
            R.Complete("jiang_auto");
            Assert.AreEqual(2, sim.Ctx.Automation.Level("fishing"));
            Assert.AreEqual(sim.Config.balance.AutomationClicks(2), sim.Ctx.Automation.Status("fishing").budget);
            R.Complete("kang_auto");
            Assert.AreEqual(sim.Config.balance.AutomationClicks(2) + 1, sim.Ctx.Automation.Status("fishing").budget, "autoboost +1 node per tick");
            // a bonus never lowers an owned level (a migrated perk may be higher)
            sim.State.bonuses.Set("hall", 3);
            R.Complete("qingyun_hall");
            Assert.AreEqual(3, sim.Bonus("hall"));
            // bridges: +2 carry, 15 % faster sends
            R.Complete("jiang_bridges");
            Assert.AreEqual(2, sim.Ctx.Logistics.BridgeCarryBonus);
            Assert.AreEqual(1.15, sim.Ctx.Logistics.BridgeSendFactor, 1e-9);
        }

        [Test]
        public void GateUtility_HeavenlyGateCosts25PercentLess()
        {
            var sim = SimTestUtil.NewSim(out _);
            var gate = sim.Config.buildings.First(b => b.ending);
            var full = new ItemCounts(); sim.Buildings.CostInto(gate, full);
            sim.Requests.Complete("xuan_gate");
            var cut = new ItemCounts(); sim.Buildings.CostInto(gate, cut);
            foreach (var c in gate.cost)
                Assert.AreEqual(System.Math.Max(1, (int)System.Math.Ceiling(c.qty * 0.75 - 1e-9)), cut.Get(c.item), c.item);
            Assert.Less(cut.Total(), full.Total());
        }

        [Test]
        public void WaitReason_NamesTheLockedIsland_ThenClears()
        {
            var sim = SimTestUtil.NewSim(out _);
            StringAssert.Contains("Farm", sim.Requests.WaitReason("lin_stores"));
            Assert.IsNull(sim.Requests.WaitReason("lin_nursery"));
            sim.State.world.SetUnlocked("farm", true);
            Assert.IsNull(sim.Requests.WaitReason("lin_stores"));
            StringAssert.Contains("stage 3", sim.Requests.WaitReason("ouyang_fuel"));
        }

        [Test]
        public void SpiritSnare_StrikesAFoxInReach()
        {
            var sim = SimTestUtil.NewSim(out var clock);
            var a = sim.State.Area("center");
            // a fox right next to a built snare
            var en = new Enemy { id = a.nextEnemyId++, x = 20 * 32 + 16, y = 20 * 32 + 16, hp = 3, maxHp = 3, tx = 20 * 32 + 16, ty = 20 * 32 + 16 };
            a.enemies.Add(en);
            a.buildings.Add(new Building { id = a.nextBuildId++, type = "spirit_snare", row = 21, col = 21, built = true });
            int hp0 = en.hp;
            sim.Buildings.TickSnares("center", clock.NowMs);
            Assert.AreEqual(hp0 - 1, en.hp);
            sim.Buildings.TickSnares("center", clock.NowMs + 10);
            Assert.AreEqual(hp0 - 1, en.hp, "once per rateMs");
        }

        [Test]
        public void Save_RoundTrip_KeepsDonePaidAndPicks()
        {
            var sim = SimTestUtil.NewSim(out var clock);
            var R = sim.Requests;
            R.Complete("kang_shaft");
            R.Pick("lin_snare");
            sim.Hand.Add("stone", 3);
            FeedAll(sim, "lin");
            var s = SaveCodec.Deserialize(SaveCodec.Serialize(sim.State), sim.Config, clock.NowMs);
            Assert.IsNotNull(s);
            CollectionAssert.AreEqual(new[] { "kang_shaft" }, s.requests.done);
            Assert.AreEqual(3, s.requests.paid.Single(p => p.id == "lin_snare").paid.Get("stone"));
            Assert.AreEqual("lin_snare", s.requests.picked.Single(p => p.npc == "lin").id);
        }

        [Test]
        public void Save_Sanitize_DropsUnknownAndCapsInstallments()
        {
            var sim = SimTestUtil.NewSim(out var clock);
            var r = sim.State.requests;
            r.done.Add("nope"); r.done.Add("kang_shaft"); r.done.Add("kang_shaft");
            r.paid.Add(new RequestPaid { id = "lin_snare" }); r.paid[0].paid.Set("stone", 999); r.paid[0].paid.Set("wood", 4);
            r.paid.Add(new RequestPaid { id = "kang_shaft" }); r.paid[1].paid.Set("tools", 1);
            r.picked.Add(new RequestPick { npc = "lin", id = "kang_auto" });
            var s = SaveCodec.Deserialize(SaveCodec.Serialize(sim.State), sim.Config, clock.NowMs);
            CollectionAssert.AreEqual(new[] { "kang_shaft" }, s.requests.done);
            Assert.AreEqual(1, s.requests.paid.Count, "done request's installments dropped");
            Assert.AreEqual(sim.Config.Request("lin_snare").needs.First(n => n.item == "stone").qty, s.requests.paid[0].paid.Get("stone"), "capped");
            Assert.AreEqual(0, s.requests.paid[0].paid.Get("wood"), "item the request does not take");
            Assert.AreEqual(0, s.requests.picked.Count, "a pick of another NPC's card");
        }

        [Test]
        public void SaveV3_OwnedPerksGiftTheirSuccessorRequests()
        {
            var sim = SimTestUtil.NewSim(out var clock);
            // a schema-3 save: no requests yet; migrated perks kept as bonuses + the legacy record
            sim.State.legacyPerks.Set("hands", 2);
            sim.State.legacyPerks.Set("autoboost", 1);
            sim.State.legacyPerks.Set("vigor", 3);          // no successor
            sim.State.bonuses.Set("hands", 2);
            sim.State.bonuses.Set("autoboost", 1);
            sim.State.requests = new RequestState();
            string json = Regex.Replace(SaveCodec.Serialize(sim.State), "\"schemaVersion\":\\s*" + GameState.SchemaVersion, "\"schemaVersion\":3");
            json = Regex.Replace(json, ",\"requests\":\\{[^{}]*(\\{[^{}]*\\}[^{}]*)*\\}", "");
            StringAssert.DoesNotContain("\"requests\"", json);
            var s = SaveCodec.Deserialize(json, sim.Config, clock.NowMs);
            Assert.IsNotNull(s);
            CollectionAssert.AreEquivalent(new[] { "lin_stores", "kang_auto" }, s.requests.done);
            CollectionAssert.AreEquivalent(new[] { "lin_stores", "kang_auto" }, s.requests.gifted);
            Assert.AreEqual(2, s.Bonus("hands"), "never lowered");
            Assert.AreEqual(1, s.Bonus("storage"), "the gifted request's full reward");
            // the gifted request is finished in play too
            var sim2 = new Simulation(sim.Config, s, clock, new XorShiftRng(1));
            sim2.InitAllAreas();
            Assert.IsTrue(sim2.Requests.IsDone("lin_stores"));
            Assert.AreEqual("lin_nursery", sim2.Requests.Picked("lin"));
            Assert.IsNotNull(sim2.Requests.NpcBuilding("xuan"), "NPCs inserted into the old save at boot");
        }
    }
}
