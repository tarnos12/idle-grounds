using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IdleGrounds.Game;
using IdleGrounds.Sim;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace IdleGrounds.PlayMode.Tests
{
    /// <summary>
    /// End-to-end smoke tests: load Game.unity with a FRESH save and drive the real scene. The user's real
    /// save (persistentDataPath/idle-grounds-save.json) is backed up byte-for-byte before each test and
    /// restored after it; SaveService / GameRunner are destroyed before the restore so nothing
    /// (autosave, OnApplicationQuit) can overwrite it again.
    /// </summary>
    public class GameSmokeTests
    {
        const string SceneName = "Game";
        const string Center = "center";

        byte[] savedBytes, savedTmpBytes;

        // ------------------------------------------------------------------ harness

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            string p = SaveService.SavePath;
            savedBytes = File.Exists(p) ? File.ReadAllBytes(p) : null;
            savedTmpBytes = File.Exists(p + ".tmp") ? File.ReadAllBytes(p + ".tmp") : null;
            DeleteSave();
            yield return LoadGame();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            // stop every writer first, then put the user's file back
            if (SaveService.Instance != null) Object.Destroy(SaveService.Instance.gameObject);
            if (GameRunner.Instance != null) Object.Destroy(GameRunner.Instance.gameObject);
            yield return null;
            DeleteSave();
            string p = SaveService.SavePath;
            if (savedBytes != null) File.WriteAllBytes(p, savedBytes);
            if (savedTmpBytes != null) File.WriteAllBytes(p + ".tmp", savedTmpBytes);
        }

        static void DeleteSave()
        {
            string p = SaveService.SavePath;
            if (File.Exists(p)) File.Delete(p);
            if (File.Exists(p + ".tmp")) File.Delete(p + ".tmp");
        }

        static IEnumerator LoadGame()
        {
            var op = SceneManager.LoadSceneAsync(SceneName, LoadSceneMode.Single);
            Assert.IsNotNull(op, "scene '" + SceneName + "' must be in Build Settings");
            while (!op.isDone) yield return null;
            for (int i = 0; i < 3; i++) yield return null;     // Awake/Start + a few LateUpdate view syncs
        }

        static IEnumerator Wait(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end) yield return null;
        }

        static Simulation Sim => GameRunner.Instance.Sim;
        static GameState S => GameRunner.Instance.State;

        /// <summary>Free spot for a building (sim placement rules).</summary>
        static (int r, int c) FindSpot(string area, string type)
        {
            for (int r = 20; r < 80; r += 2)
                for (int c = 20; c < 80; c += 2)
                    if (Sim.PlaceReason(area, type, r, c) == null) return (r, c);
            Assert.Fail("no free spot for " + type + " in " + area);
            return (0, 0);
        }

        /// <summary>Hand-feed one item type into a building, like repeated right-clicks.</summary>
        static void Feed(string area, Building b, string item, int n)
        {
            var (x, y) = Sim.World.BuildingCenterPx(b);
            int guard = 0;
            while (n > 0 && guard++ < 200)
            {
                int add = Mathf.Min(n, Sim.Hand.Space());
                Assert.Greater(add, 0, "hand has no room");
                Sim.Hand.Add(item, add);
                Sim.Hand.MoveToFront(item);
                for (int k = 0; k < 100 && Sim.Hand.Count(item) > 0; k++)
                {
                    if (Sim.DropFromHand(area, x, y, true) == null) break;
                }
                int left = Sim.Hand.Count(item);
                n -= add - left;
                if (left > 0) { Sim.Hand.Take(item, left); break; }   // refused: building doesn't want more
            }
        }

        static Building BuildViaHand(string area, string type)
        {
            var (r, c) = FindSpot(area, type);
            var b = Sim.PlaceGhost(area, type, r, c);
            Assert.IsNotNull(b, "PlaceGhost " + type + " (" + Sim.PlaceReason(area, type, r, c) + ")");
            Assert.IsFalse(b.built);
            foreach (var cost in Sim.Config.Building(type).cost) Feed(area, b, cost.item, cost.qty);
            return b;
        }

        // ------------------------------------------------------------------ 1. boot

        [UnityTest, Timeout(60000)]
        public IEnumerator Boot_SceneLoads_WorldViewsExist()
        {
            Assert.IsNotNull(GameRunner.Instance, "GameRunner");
            Assert.IsNotNull(Sim, "Sim");
            Assert.IsTrue(GameRunner.Instance.FreshRun, "fresh save expected");
            yield return Wait(1.5f);

            var c = S.Area(Center);
            Assert.IsTrue(GameRunner.Instance.IsUnlocked(Center));
            Assert.IsNotNull(GameRunner.Instance.IslandObject(Center), "Center Island object");
            var altar = c.buildings.FirstOrDefault(b => b.type == "center");
            var dragon = c.buildings.FirstOrDefault(b => b.type == "dragon");
            Assert.IsNotNull(altar, "Altar");
            Assert.IsNotNull(dragon, "Dragon");
            int starter = c.buildings.Count(b => b.starter);
            Assert.AreEqual(0, starter, "a new game places no starter buildings (owner 2026-10-13)");

            var bvs = Object.FindFirstObjectByType<BuildingViewSync>();
            Assert.IsNotNull(bvs, "BuildingViewSync");
            Assert.IsNotNull(bvs.Find(Center, altar.id), "Altar view");
            Assert.IsNotNull(bvs.Find(Center, dragon.id), "Dragon view");
            int starterViews = c.buildings.Count(b => b.starter && bvs.Find(Center, b.id) != null);
            Assert.AreEqual(starter, starterViews, "every starter building has a view");

            LogAssert.NoUnexpectedReceived();
        }

        // ------------------------------------------------------------------ 2. core loop

        [UnityTest, Timeout(60000)]
        public IEnumerator CoreLoop_HarvestAndVacuum_FillsHand()
        {
            var hand = Object.FindFirstObjectByType<HandController>();
            var world = Object.FindFirstObjectByType<WorldViewSync>();
            Assert.IsNotNull(hand, "HandController");
            Assert.IsNotNull(world, "WorldViewSync");
            var space = GameRunner.Instance.Space;
            var area = S.Area(Center);

            var tree = area.nodes.FirstOrDefault(n => n.kind == "spirittree");
            Assert.IsNotNull(tree, "Spirit Tree");
            long gatheredBefore = S.stats.totalGathered;

            // hold-harvest the tree through the hand controller
            hand.DebugPointAt(space.PxToWorld(Center, (tree.col + tree.size / 2.0) * 32, (tree.row + tree.size / 2.0) * 32));
            hand.DebugLeftDown();
            yield return Wait(3f);
            hand.DebugLeftUp();
            Assert.Greater(area.ground.Count, 0, "ground items exist");

            // vacuum the nearest ground item
            Sim.Hand.Take("wood", 1000);
            var g = area.ground.OrderBy(x => x.x * x.x + x.y * x.y).First();
            hand.DebugPointAt(space.PxToWorld(Center, g.x, g.y));
            hand.DebugLeftDown();
            yield return Wait(1.5f);
            hand.DebugLeftUp();
            hand.ReleaseDebugCursor();

            Assert.Greater(Sim.Hand.Total(), 0, "hand has items after vacuuming");
            yield return null;
            Assert.Greater(world.GroundViewCount, 0, "ground item views");
            Assert.Greater(world.NodeViewCount, 0, "node views");
        }

        // ------------------------------------------------------------------ 3. logistics

        [UnityTest, Timeout(120000)]
        public IEnumerator Logistics_WispLaunches_ConverterCompletes()
        {
            int launches = 0;
            Sim.Events.WispLaunched += (a, w) => launches++;
            var wispViews = Object.FindFirstObjectByType<WispViewSync>();
            Assert.IsNotNull(wispViews, "WispViewSync");

            // a new game has no buildings (owner 2026-10-13): lay the legacy starter network for this logistics smoke
            S.starterPlaced = false;
            Sim.Buildings.SetupStarterNetwork();
            bool sawWispView = false, crafted = false;
            // Deadline = wisp delivery allowance (18 s) + the slowest starter converter batch, read from the
            // recipe data (BatchMs = timeMs * timeScale * world factor), so a recipe retune can't re-break this.
            double slowestBatchMs = 0;
            foreach (var cb in S.Area(Center).buildings)
                if (cb.built && Sim.Converters.RecipeOf(cb) != null)
                    slowestBatchMs = System.Math.Max(slowestBatchMs, Sim.Converters.BatchMs(cb, Sim.Ctx.Now));
            float end = Time.realtimeSinceStartup + 18f + (float)(slowestBatchMs / 1000.0) * 1.5f;
            while (Time.realtimeSinceStartup < end && !(launches > 0 && sawWispView && crafted))
            {
                if (wispViews.ViewCount > 0) sawWispView = true;
                if (S.stats.totalCrafted > 0) crafted = true;
                yield return null;
            }
            Assert.IsTrue(launches > 0 || S.Area(Center).wisps.Count > 0, "a wisp launched");
            Assert.IsTrue(sawWispView, "a wisp view appeared");
            Assert.IsTrue(crafted, "a converter batch completed (stats.totalCrafted=" + S.stats.totalCrafted + ")");
        }

        // ------------------------------------------------------------------ 4. build

        [UnityTest, Timeout(60000)]
        public IEnumerator Build_WispLantern_FedFromHand_Completes()
        {
            S.quest.idx = Sim.Config.quests.Count;     // reveal everything
            int before = S.Area(Center).buildings.Count;
            var b = BuildViaHand(Center, "wisp_lantern");
            Assert.IsTrue(b.built, "ghost completes once fed");
            Assert.AreEqual(before + 1, S.Area(Center).buildings.Count);
            yield return null; yield return null;
            var bvs = Object.FindFirstObjectByType<BuildingViewSync>();
            var v = bvs.Find(Center, b.id);
            Assert.IsNotNull(v, "view for the new lantern");
            Assert.AreEqual("wisp_lantern", v.Building.type);
        }

        // ------------------------------------------------------------------ 5. save round-trip

        [UnityTest, Timeout(60000)]
        public IEnumerator Save_Reload_RestoresHandAndBuildings()
        {
            S.quest.idx = Sim.Config.quests.Count;
            BuildViaHand(Center, "wisp_lantern");
            Sim.Hand.Take("wood", 1000); Sim.Hand.Take("stone", 1000);
            Sim.Hand.Add("wood", 3); Sim.Hand.Add("stone", 2);

            // snapshot + save in the same frame so nothing can tick between them
            int buildings = S.Area(Center).buildings.Count;
            int wood = Sim.Hand.Count("wood"), stone = Sim.Hand.Count("stone");
            Assert.IsNotNull(SaveService.Instance, "SaveService");
            Assert.IsTrue(SaveService.Instance.Save(), "save: " + SaveService.Instance.LastError);
            Assert.IsTrue(File.Exists(SaveService.SavePath));

            yield return LoadGame();

            Assert.IsFalse(GameRunner.Instance.FreshRun, "reload should read the save");
            Assert.AreEqual(buildings, S.Area(Center).buildings.Count, "building count");
            Assert.AreEqual(wood, Sim.Hand.Count("wood"), "hand wood");
            Assert.AreEqual(stone, Sim.Hand.Count("stone"), "hand stone");
        }

        // ------------------------------------------------------------------ 5b. requester NPCs (ADR 0007 §4)

        [UnityTest, Timeout(60000)]
        public IEnumerator Requester_LinStands_MarkerShows_PanelPicks_FeedingCompletes()
        {
            var lin = Sim.Requests.NpcBuilding("lin");
            Assert.IsNotNull(lin, "Steward Lin placed on the Center");
            yield return null;
            var bvs = Object.FindFirstObjectByType<BuildingViewSync>();
            var view = bvs.Find(Center, lin.id);
            Assert.IsNotNull(view, "NPC view");
            Assert.IsTrue(view.RealArt, "real NPC art (npc_lin idle strip)");
            var face = view.GetComponentInChildren<RequesterFaceView>(true);
            Assert.IsNotNull(face, "Requester face");
            Assert.IsTrue(face.MarkerShown, "request marker over the head");
            var bc = Object.FindFirstObjectByType<BuildController>();
            Assert.IsNotNull(bc.RequestPanel, "RequestPanel wired");
            bc.OpenRequestPanel(Center, lin);
            yield return null;
            Assert.IsTrue(bc.RequestPanelOpen, "Request panel open");
            Assert.AreEqual(3, bc.RequestPanel.Rows.Count, "three request cards");
            StringAssert.Contains("Steward Lin", bc.RequestPanel.Hint);
            bc.RequestPanel.PickRequest("lin_snare");
            yield return null;
            Assert.AreEqual("lin_snare", Sim.Requests.Picked("lin"));
            Assert.AreEqual(RequestRow.Picked, bc.RequestPanel.Rows[1].State);
            Assert.IsTrue(bc.TryEscape(), "Esc closes the Request panel");
            Assert.IsFalse(bc.RequestPanelOpen);
            // feed every remaining item of the snare card (installments) and watch the reward building unlock
            for (int guard = 0; guard < 40 && !Sim.Requests.IsDone("lin_snare"); guard++)
            {
                foreach (var e in Sim.Requests.Remaining("lin_snare")) Sim.Hand.Add(e.item, Mathf.Min(e.qty, Sim.Hand.Space()));
                for (int k = 0; k < 40; k++) { if (Sim.DropFromHand(Center, (lin.col + 1) * Sim.Config.grid.cell, (lin.row + 1) * Sim.Config.grid.cell, true) == null) break; }
                yield return null;
            }
            Assert.IsTrue(Sim.Requests.IsDone("lin_snare"), "request fulfilled through the NPC");
            Assert.IsTrue(Sim.IsBuildingUnlocked("spirit_snare"), "Spirit Snare revealed");
        }

        // ------------------------------------------------------------------ 6. island + bridge

        [UnityTest, Timeout(60000)]
        public IEnumerator Island_ShrineTributeMine_SkyPath_PairBridges_SkyWispLaunches()
        {
            const string Mine = "mine";
            S.quest.idx = Sim.Config.quests.Count;
            Assert.AreEqual(Mine, Sim.NextIsland(), "the Mine is the Shrine's first Tribute");
            var shrine = Sim.Shrine.Building();
            Assert.IsNotNull(shrine, "Sky-Bridge Shrine placed");
            // ADR 0007: the Shrine panel lists the fixed order
            var bc = Object.FindFirstObjectByType<BuildController>();
            Assert.IsNotNull(bc.ShrinePanel, "ShrinePanel wired");
            bc.OpenShrinePanel(Sim.Shrine.Area, shrine);
            yield return null;
            Assert.IsTrue(bc.ShrinePanelOpen, "Shrine panel open");
            Assert.AreEqual(Sim.Config.ShrineOrder.Count, bc.ShrinePanel.Rows.Count, "one row per Island");
            StringAssert.Contains("Mine", bc.ShrinePanel.Hint);
            bc.CloseShrinePanel();
            // pay the Mine Tribute from the hand (installments)
            for (int i = 0; i < 20 && !Sim.World.IsAreaUnlocked(Mine); i++)
            {
                var rem = Sim.UnlockRemaining(Mine);
                foreach (var e in rem) Sim.Hand.Add(e.item, Mathf.Min(e.qty, Sim.Hand.Space()));
                Sim.UnlockArea(Mine);
            }
            Assert.IsTrue(Sim.World.IsAreaUnlocked(Mine), "Mine unlocked");
            yield return null; yield return null;
            Assert.IsTrue(GameRunner.Instance.IsUnlocked(Mine));
            var paths = Object.FindFirstObjectByType<SkyPathSync>();
            Assert.IsNotNull(paths, "SkyPathSync");
            Assert.IsTrue(paths.HasPath(Mine), "a Sky Path rose to the Mine");
            Assert.Greater(paths.TileCount(Mine), 5, "the path spans the sky");
            Assert.IsTrue(Sim.IsBuildingUnlocked("spirit_bridge"), "bridge revealed with two Islands");

            var a = BuildViaHand(Center, "spirit_bridge");
            var b = BuildViaHand(Mine, "spirit_bridge");
            Assert.IsTrue(a.built && b.built, "both bridges built");
            Assert.IsNull(Sim.PairBridges(Center, a.id, Mine, b.id), "pairing refused");
            Assert.AreSame(b, Sim.BridgePartner(Center, a));

            var sender = a.pairSends ? a : b;
            sender.inv ??= new List<HandStack>();
            sender.inv.Add(new HandStack("wood", 3));

            var sky = Object.FindFirstObjectByType<SkyWispViewSync>();
            Assert.IsNotNull(sky, "SkyWispViewSync");
            bool viewSeen = false;
            float end = Time.realtimeSinceStartup + 12f;
            while (Time.realtimeSinceStartup < end && !(Sim.SkyWisps.Count > 0 && viewSeen))
            {
                if (sky.ViewCount > 0) viewSeen = true;
                yield return null;
            }
            Assert.Greater(Sim.SkyWisps.Count, 0, "a sky wisp launched");
            Assert.IsTrue(viewSeen, "sky wisp view appeared");
        }

        // ------------------------------------------------------------------ 7. generator working state

        [UnityTest, Timeout(60000)]
        public IEnumerator Generator_ReportsWorking_WhileProducing_CodeAnimPlays()
        {
            S.quest.idx = Sim.Config.quests.Count;
            S.dragon.stage = 4;
            var (r, c) = FindSpot(Center, "herb_garden");
            var hg = Sim.Buildings.PlaceBuilt(Center, "herb_garden", r, c, starter: false);
            Assert.IsNotNull(hg);
            yield return null; yield return null;
            var bvs = Object.FindFirstObjectByType<BuildingViewSync>();
            var v = bvs.Find(Center, hg.id);
            Assert.IsNotNull(v, "herb garden view");
            var face = v.GetComponentInChildren<GeneratorFaceView>(true);
            Assert.IsNotNull(face, "generator prefab variant has a GeneratorFaceView");
            v.Refresh();                                   // culling-independent: refresh it directly
            Assert.IsTrue(face.IsActive(v), "a fresh generator reports working");
            if (v.CodeAnim != null) Assert.IsTrue(v.CodeAnim.Playing, "code animation plays while working");
            else Debug.Log("[test] herb_garden has no code animation bound (no @64 art?) - face check only");

            // stall: fill its output pile (§9.5)
            var (x, y) = Sim.World.BuildingCenterPx(hg);
            Sim.Ground.DropGround(Center, "spirit_herb", Sim.Config.balance.outputPileMax, x, y, GroundTag.Crafted);
            v.Refresh();
            Assert.IsFalse(face.IsActive(v), "output pile full: not working");
            if (v.CodeAnim != null) Assert.IsFalse(v.CodeAnim.Playing, "code animation stops when stalled");
            S.Area(Center).ground.RemoveAll(g => g.item == "spirit_herb");
            v.Refresh();
            Assert.IsTrue(face.IsActive(v), "pile picked up: working again");
        }

        // ------------------------------------------------------------------ 8. decor under buildings

        /// <summary>A Center Island flower tile with a free spot for <paramref name="type"/> whose footprint covers it.</summary>
        static bool FlowerSpot(UnityEngine.Tilemaps.Tilemap fl, Island isl, string type, out Vector3Int tileCell, out int row, out int col)
        {
            var def = Sim.Config.Building(type);
            foreach (var p in fl.cellBounds.allPositionsWithin)
            {
                if (fl.GetTile(p) == null) continue;
                var ic = isl.WorldToCell(fl.GetCellCenterWorld(p));     // (col, row)
                for (int dr = 0; dr < def.sizeH; dr++)
                    for (int dc = 0; dc < def.sizeW; dc++)
                    {
                        int r0 = ic.y - dr, c0 = ic.x - dc;
                        if (Sim.PlaceReason(Center, type, r0, c0) == null) { tileCell = p; row = r0; col = c0; return true; }
                    }
            }
            tileCell = default; row = col = 0;
            return false;
        }

        [UnityTest, Timeout(90000)]
        public IEnumerator Decor_HiddenUnderBuildings_RestoredOnDemolish_AndAtLoad()
        {
            S.quest.idx = Sim.Config.quests.Count;
            S.dragon.stage = 4;
            var isl = GameRunner.Instance.IslandObject(Center);
            // an Island with its own ground texture (ART-SPEC 3.11) keeps its floor plants in Scatter and has no Flowers map
            string layer = isl.transform.Find(DecorCover.DressingRoot + "/Flowers") != null ? "/Flowers" : "/Scatter";
            var flT = isl.transform.Find(DecorCover.DressingRoot + layer);
            Assert.IsNotNull(flT, "Center Island has a dressing tilemap with flowers");
            var fl = flT.GetComponent<UnityEngine.Tilemaps.Tilemap>();
            const string type = "jade_carver";
            Assert.IsTrue(FlowerSpot(fl, isl, type, out var cell, out int row, out int col), "a flower tile with room for a " + type);
            var tile = fl.GetTile(cell);

            // ghost placed on it: hidden; demolished: back
            var g = Sim.PlaceGhost(Center, type, row, col);
            Assert.IsNotNull(g, "ghost");
            yield return null; yield return null;
            Assert.IsNull(fl.GetTile(cell), "flower hidden under the ghost");
            Assert.IsTrue(Sim.Demolish(Center, g.id), "demolish ghost");
            yield return null; yield return null;
            Assert.AreSame(tile, fl.GetTile(cell), "flower restored after demolish");

            // a finished building present at load hides it too
            var b = Sim.Buildings.PlaceBuilt(Center, type, row, col, starter: false);
            Assert.IsNotNull(b);
            Assert.AreEqual(row, b.row); Assert.AreEqual(col, b.col);
            Assert.IsTrue(SaveService.Instance.Save(), "save: " + SaveService.Instance.LastError);
            yield return LoadGame();
            Assert.IsFalse(GameRunner.Instance.FreshRun, "reload should read the save");
            isl = GameRunner.Instance.IslandObject(Center);
            fl = isl.transform.Find(DecorCover.DressingRoot + layer).GetComponent<UnityEngine.Tilemaps.Tilemap>();
            Assert.IsNull(fl.GetTile(cell), "flower hidden under a building loaded from the save");
            var bvs = Object.FindFirstObjectByType<BuildingViewSync>();
            Assert.Greater(bvs.Decor.HiddenTiles, 0);
            // resource nodes are separate objects and paths a separate tilemap: the cover touches neither
            var path = isl.transform.Find(DecorCover.DressingRoot + "/Path")?.GetComponent<UnityEngine.Tilemaps.Tilemap>();
            if (path != null) { int n = 0; foreach (var p in path.cellBounds.allPositionsWithin) if (path.GetTile(p) != null) n++; Assert.Greater(n, 0, "path tiles intact"); }
        }
    }
}
