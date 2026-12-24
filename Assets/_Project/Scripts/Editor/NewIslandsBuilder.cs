using System.Collections.Generic;
using System.IO;
using IdleGrounds.Game;
using IdleGrounds.Game.Data;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace IdleGrounds.Editor
{
    /// <summary>
    /// ADR 0007 Phase 4: puts the four new Islands (Lotus Marsh, Thunder Crag, Azure Beast Ravine, Tribulation Peak) into
    /// Game.unity without rebuilding the seven built ones: the delivered blob sheets go to Art/Islands, the missing Islands are
    /// built at their WORLD.islands position (<see cref="WorldBuilder.BuildMissing"/>), get a coast from a stable seed, the
    /// derived rim / underside / veil, the dressing with the AT1 auto tiles (§3.10.3: auto ground fills, overlay clusters, the
    /// Lotus marsh water) and the zone overlays; everything is saved to its Island prefab. Sky Paths and camera bounds are
    /// runtime (SkyPathSync, CameraController). Run "Idle Grounds/Data/Import From JSON" first.
    /// </summary>
    public static class NewIslandsBuilder
    {
        public static readonly string[] Keys = { "lotus", "thunder", "ravine", "tribulation" };
        const string DatabasePath = "Assets/_Project/Data/GameDatabase.asset";
        const string Incoming = "Assets/_Project/Art/Incoming/islands/";

        [MenuItem("Idle Grounds/World/Build Phase 4 Islands (ADR 0007)")]
        public static void BuildMenu()
        {
            var made = Build();
            Debug.Log("[IdleGrounds] Phase 4 Islands: built " + made.Count + " (" + string.Join(", ", made) + ")");
        }

        /// <summary>Stable per-Island seed (string.GetHashCode is not stable across runtimes).</summary>
        static int Seed(string key)
        {
            unchecked
            {
                int h = 2166136;
                foreach (char ch in key) h = h * 16777619 ^ ch;
                return (h & 0x7FFFFFFF) | 1;
            }
        }

        public static List<string> Build()
        {
            // the delivered 47-blob coast sheets replace the placeholders before the Rule Tiles are made
            foreach (var k in Keys)
            {
                string src = Incoming + "island_" + k + "_ground_blob_32x32_47f.png", dst = IslandArtBuilder.BlobPath(k);
                if (File.Exists(src) && !File.Exists(dst)) { File.Copy(src, dst); AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport); }
            }
            AutoTileBuilder.EnsureAll();
            List<string> made;
            IslandPrefabs.Only = Keys;      // the 7 built Islands stay connected prefab instances (no re-save churn)
            try
            {
            using (IslandPrefabs.Edit())
            {
                made = WorldBuilder.BuildMissing();
                Place();
                foreach (var isl in Object.FindObjectsByType<Island>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (!made.Contains(isl.islandKey) || isl.name != "Island_" + isl.islandKey) continue;
                    IslandCoastBuilder.PaintCoast(isl, Seed(isl.islandKey));
                    IslandCoastBuilder.RebuildDerived(isl);
                    IslandDressingBuilder.BuildIsland(isl);
                }
                var db = AssetDatabase.LoadAssetAtPath<GameDatabase>(DatabasePath);
                WorldBuilder.BuildZoneOverlays(db, made);
            }
            }
            finally { IslandPrefabs.Only = null; }
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            return made;
        }

        /// <summary>
        /// Places the Phase 4 Islands on the scene's own grid (the scene is the authority: GameRunner pushes the offsets to the
        /// sim): columns from Farm / Center / Mine (Ravine one column east of the Volcano), rows from the Center -> Fishing
        /// step (Lotus, Tribulation, Thunder one row south of Grove, Fishing, Volcano). Returns false if a built Island is missing.
        /// </summary>
        public static bool Place()
        {
            var by = new Dictionary<string, Island>();
            foreach (var isl in Object.FindObjectsByType<Island>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (!string.IsNullOrEmpty(isl.islandKey) && isl.name == "Island_" + isl.islandKey) by[isl.islandKey] = isl;
            foreach (var k in new[] { "farm", "center", "mine", "grove", "fishing", "volcano" })
                if (!by.ContainsKey(k)) { Debug.LogError("[IdleGrounds] Place: " + k + " missing"); return false; }
            Vector3 P(string k) => by[k].transform.position;
            float x0 = P("grove").x, x1 = P("fishing").x, x2 = P("volcano").x, x3 = x2 + (P("mine").x - P("center").x);
            float y1 = P("fishing").y, step = P("center").y - P("fishing").y, y2 = y1 - step;
            var at = new Dictionary<string, Vector3>
            {
                { "lotus", new Vector3(x0, y2, 0f) }, { "tribulation", new Vector3(x1, y2, 0f) },
                { "thunder", new Vector3(x2, y2, 0f) }, { "ravine", new Vector3(x3, P("volcano").y, 0f) },
            };
            foreach (var kv in at)
                if (by.TryGetValue(kv.Key, out var isl))
                {
                    isl.transform.position = new Vector3(Mathf.Round(kv.Value.x), Mathf.Round(kv.Value.y), 0f);
                    EditorUtility.SetDirty(isl.transform);
                    Debug.Log("[IdleGrounds] " + kv.Key + " placed at " + isl.transform.position);
                }
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            return true;
        }

        [MenuItem("Idle Grounds/World/Place Phase 4 Islands (scene grid)")]
        public static void PlaceMenu() { Place(); }

        /// <summary>Re-dresses only the Phase 4 Islands (after an art or auto-tile change); the built Islands are untouched.</summary>
        [MenuItem("Idle Grounds/World/Rebuild Phase 4 Island Dressing")]
        public static void RedressMenu()
        {
            IslandPrefabs.Only = Keys;
            try
            {
            using (IslandPrefabs.Edit())
                foreach (var isl in Object.FindObjectsByType<Island>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    if (System.Array.IndexOf(Keys, isl.islandKey) >= 0 && isl.name == "Island_" + isl.islandKey)
                    {
                        IslandCoastBuilder.RebuildDerived(isl);
                        IslandDressingBuilder.BuildIsland(isl);
                    }
            }
            finally { IslandPrefabs.Only = null; }
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }
    }
}
