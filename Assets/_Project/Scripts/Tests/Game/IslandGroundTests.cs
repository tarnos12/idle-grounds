using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace IdleGrounds.Game.Tests
{
    /// <summary>The generated Island prefabs: ground layers have a defined order, margin decor stays off the play square,
    /// and the ground tint reaches only the ground.</summary>
    public class IslandGroundTests
    {
        const string PrefabDir = "Assets/_Project/Prefabs/Islands/Generated";

        static IEnumerable<Island> Islands()
        {
            var guids = AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir });
            Assert.AreEqual(11, guids.Length, "Island prefabs");
            foreach (var g in guids) yield return AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)).GetComponent<Island>();
        }

        /// <summary>Island cells touched by the sprites of a tilemap (a patch sprite is several cells wide).</summary>
        static HashSet<Vector2Int> Covered(Tilemap tm)
        {
            var res = new HashSet<Vector2Int>();
            foreach (var c in tm.cellBounds.allPositionsWithin)
            {
                var s = tm.GetSprite(c);
                if (s == null) continue;
                const float e = 0.02f;
                var o = (Vector2)tm.transform.localPosition + new Vector2(c.x + 0.5f, c.y + 0.5f);
                for (int y = Mathf.FloorToInt(o.y + s.bounds.min.y + e); y <= Mathf.FloorToInt(o.y + s.bounds.max.y - e); y++)
                    for (int x = Mathf.FloorToInt(o.x + s.bounds.min.x + e); x <= Mathf.FloorToInt(o.x + s.bounds.max.x - e); x++)
                        res.Add(new Vector2Int(x, y));
            }
            return res;
        }

        [Test]
        public void OverlappingGroundTilemaps_NeverTieOnSortingOrder()
        {
            var errors = new List<string>();
            foreach (var isl in Islands())
            {
                var byOrder = new Dictionary<int, List<Tilemap>>();
                foreach (var r in isl.GetComponentsInChildren<TilemapRenderer>(true))
                {
                    if (r.sortingLayerName != "Ground") continue;
                    if (!byOrder.TryGetValue(r.sortingOrder, out var l)) byOrder[r.sortingOrder] = l = new List<Tilemap>();
                    l.Add(r.GetComponent<Tilemap>());
                }
                Assert.Greater(byOrder.Count, 5, isl.islandKey + ": ground tilemaps found");
                foreach (var kv in byOrder)
                    for (int i = 0; i < kv.Value.Count; i++)
                        for (int j = i + 1; j < kv.Value.Count; j++)
                        {
                            var both = Covered(kv.Value[i]);
                            both.IntersectWith(Covered(kv.Value[j]));
                            if (both.Count > 0) errors.Add($"{isl.islandKey}: {kv.Value[i].name} and {kv.Value[j].name} both {kv.Key}, {both.Count} shared cells");
                        }
            }
            Assert.IsEmpty(errors, string.Join("\n", errors));
        }

        [Test]
        public void MarginDecor_StaysOffThePlaySquare()
        {
            foreach (var isl in Islands())
            {
                int n = 0;
                foreach (Transform t in isl.transform.Find("Boundary"))
                {
                    var sr = t.GetComponent<SpriteRenderer>();
                    if (sr == null) continue;
                    n++;
                    var foot = new Vector2(t.localPosition.x, t.localPosition.y + sr.sprite.bounds.min.y * t.localScale.y);
                    bool inside = foot.x > 0f && foot.x < Island.Cells && foot.y < 0f && foot.y > -Island.Cells;
                    Assert.IsFalse(inside, $"{isl.islandKey}: {t.name} stands on the play square at {foot}");
                    StringAssert.DoesNotStartWith("node_", sr.sprite.name, isl.islandKey);
                    StringAssert.DoesNotStartWith("item_", sr.sprite.name, isl.islandKey);
                }
                Assert.Greater(n, 0, isl.islandKey + ": margin decor");
            }
        }

        [Test]
        public void GroundTint_LeavesWallsAndPropsTheirHue()
        {
            foreach (var prefab in Islands())
            {
                var isl = Object.Instantiate(prefab);
                try
                {
                    DecorStyle.Apply(isl);
                    foreach (var name in new[] { "CliffRim", "Dressing/CoastSide" })
                    {
                        var c = isl.transform.Find(name).GetComponent<Tilemap>().color;
                        Assert.LessOrEqual(Mathf.Max(c.r, c.g, c.b) - Mathf.Min(c.r, c.g, c.b), 0.11f, prefab.islandKey + " " + name + ": recoloured " + c);
                    }
                    Assert.AreEqual(DecorStyle.GroundTint(prefab.islandKey), isl.coast.color, prefab.islandKey + " coast");
                    foreach (Transform t in isl.transform.Find("Boundary"))
                    {
                        var sr = t.GetComponent<SpriteRenderer>();
                        if (sr != null) Assert.AreEqual(DecorStyle.DecorTint, sr.color, prefab.islandKey + " " + t.name);
                    }
                }
                finally { Object.DestroyImmediate(isl.gameObject); }
            }
        }
    }
}
