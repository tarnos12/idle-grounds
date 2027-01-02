using System.IO;
using System.Linq;
using IdleGrounds.Game.Data;
using IdleGrounds.Sim;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace IdleGrounds.Game.Tests
{
    public class GameDatabaseTests
    {
        const string DbPath = "Assets/_Project/Data/GameDatabase.asset";
        const string JsonPath = "Assets/_Project/Data/Source/game-data.json";

        GameDatabase db;
        GameConfig built, json;

        [SetUp]
        public void SetUp()
        {
            db = AssetDatabase.LoadAssetAtPath<GameDatabase>(DbPath);
            Assert.IsNotNull(db, "GameDatabase.asset missing - run Idle Grounds/Data/Import From JSON");
            built = db.BuildConfig();
            json = GameConfigJson.Load(File.ReadAllText(JsonPath));
        }

        [Test]
        public void BuildConfig_Validates()
        {
            var errs = built.Validate();
            Assert.That(errs, Is.Empty, string.Join("\n", errs));
        }

        [Test]
        public void Counts_MatchJson()
        {
            Assert.AreEqual(json.items.Count, built.items.Count, "items");
            Assert.AreEqual(json.regions.Count, built.regions.Count, "regions");
            Assert.AreEqual(json.buildings.Count, built.buildings.Count, "buildings");
            Assert.AreEqual(json.buildings.Sum(b => b.recipes.Count), built.buildings.Sum(b => b.recipes.Count), "recipes");
            Assert.AreEqual(json.upgradeTree.Count, built.upgradeTree.Count, "upgrades");
            Assert.AreEqual(json.quests.Count, built.quests.Count, "quests");
            Assert.AreEqual(json.dragonStages.Count, built.dragonStages.Count, "dragon stages");
            Assert.AreEqual(json.dragonBuffs.Count, built.dragonBuffs.Count, "dragon buffs");
            Assert.AreEqual(json.zones.Count, built.zones.Count, "zones");
            Assert.AreEqual(json.reveal.Count, built.reveal.Count, "reveal");
        }

        /// <summary>One grid size everywhere: the data, the imported database, and the constant scene code and editor builders use.</summary>
        [Test]
        public void GridSize_IsTheSameEverywhere()
        {
            Assert.AreEqual(Island.Cells, json.grid.cells, "GRID.cells in game-data.json (see GridDef.ShippedCells)");
            Assert.AreEqual(Island.Cells, built.grid.cells, "GameDatabase.asset - run Idle Grounds/Data/Import From JSON");
            Assert.AreEqual(json.grid.nodeScale, built.grid.nodeScale);
        }

        /// <summary>Game.unity and WORLD.islands hold the same Island positions. The scene wins in play, the data in the sim tests and
        /// bots, so a drift would change bridge travel times unnoticed. Move both: Idle Grounds/World/Place Islands.</summary>
        [Test]
        public void IslandPositions_AreTheSameInTheSceneAndTheData()
        {
            var scene = EditorSceneManager.OpenPreviewScene("Assets/_Project/Scenes/Game.unity");
            try
            {
                var placed = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Island>(true))
                    .Where(i => !string.IsNullOrEmpty(i.islandKey)).ToDictionary(i => i.islandKey, i => (Vector2)i.transform.position);
                CollectionAssert.AreEquivalent(json.regions.Select(r => r.key), placed.Keys);
                foreach (var r in json.regions)
                {
                    Assert.AreEqual(new Vector2(r.islandCol, -r.islandRow), placed[r.key], r.key + ": scene vs game-data.json");
                    var b = built.Region(r.key);
                    Assert.AreEqual((r.islandCol, r.islandRow), (b.islandCol, b.islandRow), r.key + ": GameDatabase vs game-data.json");
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void Order_MatchesJson()
        {
            CollectionAssert.AreEqual(json.items.Select(i => i.key).ToArray(), built.items.Select(i => i.key).ToArray());
            CollectionAssert.AreEqual(json.regions.Select(i => i.key).ToArray(), built.regions.Select(i => i.key).ToArray());
            CollectionAssert.AreEqual(json.buildings.Select(i => i.key).ToArray(), built.buildings.Select(i => i.key).ToArray());
            CollectionAssert.AreEqual(json.quests.Select(i => i.id).ToArray(), built.quests.Select(i => i.id).ToArray());
            CollectionAssert.AreEqual(json.upgradeTree.Select(i => i.id).ToArray(), built.upgradeTree.Select(i => i.id).ToArray());
        }

        [Test]
        public void EveryItemAndBuilding_HasIcon()
        {
            foreach (var a in db.items) Assert.IsNotNull(a.icon, "item icon " + a.def.key);
            foreach (var a in db.buildings) Assert.IsNotNull(a.icon, "building icon " + a.def.key);
            Assert.IsNotNull(db.missingSprite);
        }
    }
}
