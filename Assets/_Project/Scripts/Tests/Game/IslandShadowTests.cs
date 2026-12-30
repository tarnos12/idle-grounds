using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace IdleGrounds.Game.Tests
{
    /// <summary>
    /// Island drop shadows belong to the sky: every Shadow tilemap sorts on "Sky", behind all of the Island's land,
    /// both in Game.unity (prefab instances with their overrides) and in the Island prefabs themselves.
    /// </summary>
    public class IslandShadowTests
    {
        const string ScenePath = "Assets/_Project/Scenes/Game.unity";
        const string PrefabDir = "Assets/_Project/Prefabs/Islands/Generated";
        const int IslandCount = 11;

        static void Check(Island isl, string where, List<string> errors)
        {
            var shadow = isl.transform.Find("Shadow");
            if (shadow == null) { errors.Add($"{where} {isl.islandKey}: no Shadow"); return; }
            var casts = shadow.GetComponentsInChildren<TilemapRenderer>(true);
            if (casts.Length == 0) errors.Add($"{where} {isl.islandKey}: Shadow has no renderers");
            foreach (var s in casts)
            {
                if (s.sortingLayerName != "Sky")
                    errors.Add($"{where} {isl.islandKey}: {s.transform.parent.name}/{s.name} on '{s.sortingLayerName}', expected 'Sky'");
                foreach (var land in isl.GetComponentsInChildren<TilemapRenderer>(true))
                    if (!land.transform.IsChildOf(shadow)
                        && SortingLayer.GetLayerValueFromID(s.sortingLayerID) >= SortingLayer.GetLayerValueFromID(land.sortingLayerID))
                    {
                        errors.Add($"{where} {isl.islandKey}: {s.name} does not sort below {land.name}");
                        break;
                    }
            }
        }

        [Test]
        public void SceneIslands_ShadowsSortBelowLand()
        {
            Scene scene = EditorSceneManager.OpenPreviewScene(ScenePath);
            try
            {
                var errors = new List<string>();
                int n = 0;
                foreach (var root in scene.GetRootGameObjects())
                    foreach (var isl in root.GetComponentsInChildren<Island>(true))
                    {
                        if (isl.name != "Island_" + isl.islandKey) continue;
                        n++;
                        Check(isl, "scene", errors);
                    }
                Assert.AreEqual(IslandCount, n, "Islands in Game.unity");
                Assert.IsEmpty(errors, string.Join("\n", errors));
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }

        [Test]
        public void IslandPrefabs_ShadowsSortBelowLand()
        {
            var errors = new List<string>();
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir });
            Assert.AreEqual(IslandCount, guids.Length, "Island prefabs");
            foreach (var guid in guids)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                Check(go.GetComponent<Island>(), "prefab", errors);
            }
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }
    }
}
