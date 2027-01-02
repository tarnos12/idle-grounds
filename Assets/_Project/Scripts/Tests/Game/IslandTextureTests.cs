using System.IO;
using IdleGrounds.Editor;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace IdleGrounds.Game.Tests
{
    /// <summary>ART-SPEC §3.11: seamless textures and scenery sheets. The prefab checks also pass on Islands that are not built from them yet.</summary>
    public class IslandTextureTests
    {
        const string PrefabDir = "Assets/_Project/Prefabs/Islands/Generated";

        static readonly string[] Biomes = { "center", "mine", "fishing", "farm", "grove", "volcano", "lotus", "thunder", "ravine", "tribulation", "celestial" };

        static Color32[] Read(string path, out int w, out int h)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try { Assert.IsTrue(t.LoadImage(File.ReadAllBytes(path)), path); w = t.width; h = t.height; return t.GetPixels32(); }
            finally { Object.DestroyImmediate(t); }
        }

        [Test]
        public void SeamlessTextures_AreOpaque_Sliced_AndRepeat()
        {
            int n = 0;
            foreach (var file in Directory.GetFiles(IslandTextures.Dir, "*.png"))
            {
                string path = file.Replace('\\', '/');
                if (!IslandTextures.IsSliced(path)) continue;
                n++;
                var px = Read(path, out int w, out int h);
                foreach (var c in px) if (c.a != 255) Assert.Fail(path + ": not opaque");
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                Assert.AreEqual(TextureWrapMode.Repeat, ti.wrapMode, path);
                Assert.AreEqual(FilterMode.Point, ti.filterMode, path);
                int sprites = 0;
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o is Sprite) sprites++;
                Assert.AreEqual(w / 32 * (h / 32), sprites, path + ": one sprite per cell");
            }
            Assert.GreaterOrEqual(n, 28, "ground + patch of 11 Islands, five fields, the marsh water");
        }

        [Test]
        public void SeamlessTextures_JoinAtTheBorder()
        {
            var paths = new System.Collections.Generic.List<string> { IslandTextures.WaterPath("lotus") };
            foreach (var b in Biomes) { paths.Add(IslandTextures.GroundPath(b)); paths.Add(IslandTextures.PatchPath(b)); }
            foreach (var path in paths)
            {
                var px = Read(path, out int w, out int h);
                float D(int a, int b) => Mathf.Abs(px[a].r - px[b].r) + Mathf.Abs(px[a].g - px[b].g) + Mathf.Abs(px[a].b - px[b].b);
                float border = 0f, inner = 0f;
                for (int y = 0; y < h; y++) { border += D(y * w, y * w + w - 1); for (int x = 1; x < w; x++) inner += D(y * w + x, y * w + x - 1) / (w - 1); }
                for (int x = 0; x < w; x++) { border += D(x, (h - 1) * w + x); for (int y = 1; y < h; y++) inner += D(y * w + x, (y - 1) * w + x) / (h - 1); }
                Assert.Less(border, inner * 1.5f, path + ": visible seam");
            }
        }

        [Test]
        public void CliffPicture_HasRockUnderTheLip_AndIsStable()
        {
            foreach (var biome in Biomes)
            {
                var a = IslandTextures.Cliff.Load(biome, 7);
                var b = IslandTextures.Cliff.Load(biome, 7);
                Assert.NotNull(a, biome);
                for (int u = 0; u < 3000; u += 7)
                {
                    Assert.AreEqual(255, a.Sample(0, u, 30).a, biome + " hole at " + u);
                    Assert.AreEqual(a.Sample(1, u, 20), b.Sample(1, u, 20), biome);
                    Assert.AreEqual(255, a.Side(true, u % 18, -u).a, biome);
                    Assert.AreEqual(a.Side(false, u % 18, -u), b.Side(false, u % 18, -u), biome);
                }
            }
        }

        [Test]
        public void EveryIsland_IsBuiltFromItsTextures_AndHasScenery()
        {
            foreach (var biome in Biomes)
            {
                var isl = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Island_{biome}.prefab");
                Assert.NotNull(isl, biome);
                Assert.NotNull(isl.transform.Find("Dressing/TexGround"), biome + ": ground");
                Assert.NotNull(isl.transform.Find("Dressing/TexPatch"), biome + ": patches");
                Assert.NotNull(isl.transform.Find("Boundary/Large"), biome + ": large scenery");
            }
        }

        [Test]
        public void MarshWater_IsAnimated_AndStaysInItsZone()
        {
            var isl = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabDir}/Island_lotus.prefab");
            var tm = isl.transform.Find("Dressing/Water").GetComponent<Tilemap>();
            int n = 0;
            foreach (var c in tm.cellBounds.allPositionsWithin)
            {
                var t = tm.GetTile(c);
                if (t == null) continue;
                n++;
                var a = t as AnimatedTile;
                Assert.NotNull(a, "animated at " + c);
                Assert.AreEqual(4, a.m_AnimatedSprites.Length);
                foreach (var s in a.m_AnimatedSprites) Assert.NotNull(s, "frame at " + c);
                // marsh rows 20-40, cols 17-43; the bank may reach one cell further
                Assert.IsTrue(c.x >= 16 && c.x <= 44 && -c.y - 1 >= 19 && -c.y - 1 <= 41, "water outside the marsh at " + c);
            }
            Assert.Greater(n, 200, "a real pond");
        }

        [Test]
        public void ClearOfSquare_KeepsTheWholePictureOut()
        {
            Assert.IsFalse(IslandProps.ClearOfSquare(new Vector2(30f, -30f), 3f, 4f, 61));
            Assert.IsTrue(IslandProps.ClearOfSquare(new Vector2(30f, 1f), 3f, 4f, 61), "behind the square");
            Assert.IsFalse(IslandProps.ClearOfSquare(new Vector2(30f, -62f), 3f, 4f, 61), "a tree in front of the square would cover it");
            Assert.IsTrue(IslandProps.ClearOfSquare(new Vector2(30f, -66f), 3f, 4f, 61));
            Assert.IsTrue(IslandProps.ClearOfSquare(new Vector2(-2f, -30f), 3f, 4f, 61));
            Assert.IsFalse(IslandProps.ClearOfSquare(new Vector2(-1f, -30f), 3f, 4f, 61), "its crown reaches in");
        }

        [Test]
        public void BuiltIslands_KeepSceneryOffTheSquare_AndPatchesOnLand()
        {
            foreach (var g in AssetDatabase.FindAssets("t:Prefab", new[] { PrefabDir }))
            {
                var isl = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)).GetComponent<Island>();
                foreach (Transform t in isl.transform.Find("Boundary"))
                {
                    if (t.name != "Large" && t.name != "Medium") continue;
                    var b = t.GetComponent<SpriteRenderer>().sprite.bounds;
                    var foot = new Vector2(t.localPosition.x, t.localPosition.y + b.min.y);
                    Assert.IsTrue(IslandProps.ClearOfSquare(foot, b.size.x, b.size.y, Island.Cells), $"{isl.islandKey}: {t.name} at {foot} reaches over the play square");
                }
                var patch = isl.transform.Find("Dressing/TexPatch");
                if (patch == null) continue;
                var tm = patch.GetComponent<Tilemap>();
                foreach (var c in tm.cellBounds.allPositionsWithin)
                    if (tm.GetTile(c) != null) Assert.NotNull(isl.coast.GetTile(c), $"{isl.islandKey}: patch in the sky at {c}");
            }
        }
    }
}
