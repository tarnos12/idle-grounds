using System.Collections.Generic;
using System.IO;
using IdleGrounds.Game;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace IdleGrounds.Editor
{
    /// <summary>
    /// ART-SPEC §3.11.5 scenery: <c>deco_&lt;biome&gt;_large_192x256_3f@64</c> (3 x 4 cells), <c>_medium_128x128_4f@64</c> (2 x 2) and
    /// <c>_small_64x64_6f@64</c> (1 x 1), set into the coast margin as small scenes: a large piece with medium and small ones at its foot, a
    /// medium group, or a patch of small plants, with open ground between. Outside the play square only, and a tall piece never reaches
    /// over it, so nothing covers a building, a node or a build spot; the middle of each side stays free for the Sky Paths.
    /// The <c>floor</c> frames (island-decor.json) also lie thinly on the play square in the <c>Scatter</c> tilemap, which
    /// <see cref="DecorCover"/> hides under buildings. Everything follows from the painted coast, so any Island size works.
    /// </summary>
    public static class IslandProps
    {
        const string Dir = "Assets/_Project/Art/Incoming/fixtures/";
        const string ShadowPath = IslandArtBuilder.IslandDir + "/Dressing/dress_prop_shadow_64x24.png";
        public static readonly string[] Sizes = { "large_192x256_3f", "medium_128x128_4f", "small_64x64_6f" };
        static string Sheet(string biome, int size)
        {
            string own = $"{Dir}deco_{biome}_{Sizes[size]}@64.png";
            if (size != 1 || File.Exists(own)) return own;
            string other = IslandDecor.For(biome)?.medium;      // Fishing keeps its 2 x 2 snow props (§3.11.5: no medium sheet)
            return string.IsNullOrEmpty(other) ? own : Dir + other + ".png";
        }

        /// <summary>The Island has its own scenery sheets (then the shared deco trees are not used in its margin).</summary>
        public static bool Has(string biome) => File.Exists(Sheet(biome, 0)) || File.Exists(Sheet(biome, 1)) && File.Exists(Sheet(biome, 2));

        /// <summary>Margin cells per scene.</summary>
        const int CellsPerScene = 60;      // 48 on the 93-cell Islands: their wider coasts carried more
        /// <summary>Half width of the strip kept free of large and medium pieces in the middle of each side (Sky Paths land there).</summary>
        const float PathStrip = 3f;

        sealed class Kind
        {
            public Sprite[] art;
            public float w, h, radius;
            public float[] foot, footAt;      // width and middle (cells) of each frame's lowest part
            public int[] left;                // pieces of a frame still allowed (island-decor.json "rare")
            readonly List<int> bag = new List<int>();

            /// <summary>No frame may be placed any more (island-decor.json "rare").</summary>
            public bool Used { get { foreach (int n in left) if (n > 0) return false; return true; } }

            /// <summary>The next frame: every frame once before one comes again.</summary>
            public int Next(System.Random rng)
            {
                for (int tries = 0; tries < 2; tries++)
                {
                    if (bag.Count == 0) for (int i = 0; i < art.Length; i++) if (left[i] > 0) bag.Add(i);      // rare with max 0: never used
                    while (bag.Count > 0)
                    {
                        int k = rng.Next(bag.Count), f = bag[k];
                        bag.RemoveAt(k);
                        if (left[f] > 0) return f;
                    }
                }
                return -1;
            }
        }

        static Kind Load(string biome, int size, string[] rare)
        {
            string path = Sheet(biome, size);
            if (!File.Exists(path)) return null;
            var art = IslandArtBuilder.Frames(path);
            if (art.Length == 0) return null;
            var k = new Kind { art = art, w = size == 0 ? 3f : size == 1 ? 2f : 1f, h = size == 0 ? 4f : size == 1 ? 2f : 1f, radius = size == 0 ? 1.25f : size == 1 ? 0.95f : 0.45f };
            k.foot = new float[art.Length]; k.footAt = new float[art.Length]; k.left = new int[art.Length];
            var px = CoastCurves.ReadPng(path, out int tw, out int th);
            for (int f = 0; f < art.Length; f++)
            {
                k.left[f] = int.MaxValue;
                int fw = tw / art.Length, x0 = fw, x1 = -1;
                for (int y = 0; y < th / 8; y++) for (int x = 0; x < fw; x++) if (px[y * tw + f * fw + x].a > 0) { x0 = Mathf.Min(x0, x); x1 = Mathf.Max(x1, x); }
                k.foot[f] = x1 < 0 ? k.w : (x1 - x0 + 1) / 64f;
                k.footAt[f] = x1 < 0 ? 0f : (x0 + x1 + 1 - fw) / 128f;
            }
            string name = Sizes[size].Substring(0, Sizes[size].IndexOf('_'));
            foreach (var r in rare ?? new string[0])
            {
                var p = r.Split(':');      // "large:2:2" = frame 2 of the large sheet at most twice
                if (p.Length == 3 && p[0] == name && int.TryParse(p[1], out int f) && f < art.Length) k.left[f] = int.Parse(p[2]);
            }
            return k;
        }

        /// <summary>Soft contact shadow (the art has none): a flat dark ellipse in three alpha steps.</summary>
        static Sprite Shadow()
        {
            if (!File.Exists(ShadowPath))
            {
                const int w = 64, h = 24;
                var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
                var px = new Color32[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float dx = (x + 0.5f - w / 2f) / (w / 2f), dy = (y + 0.5f - h / 2f) / (h / 2f), d = Mathf.Sqrt(dx * dx + dy * dy);
                        px[y * w + x] = new Color32(0x0D, 0x0F, 0x14, (byte)(d < 0.72f ? 92 : d < 0.87f ? 62 : d < 1f ? 32 : 0));
                    }
                t.SetPixels32(px);
                Directory.CreateDirectory(Path.GetDirectoryName(ShadowPath));
                File.WriteAllBytes(ShadowPath, t.EncodeToPNG());
                Object.DestroyImmediate(t);
                AssetDatabase.ImportAsset(ShadowPath, ImportAssetOptions.ForceSynchronousImport);
                var imp = (TextureImporter)AssetImporter.GetAtPath(ShadowPath);
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.spritePixelsPerUnit = 32;
                imp.filterMode = FilterMode.Point;
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.mipmapEnabled = false;
                imp.alphaIsTransparency = true;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(ShadowPath);
        }

        static float Snap(float v) => Mathf.Round(v * 32f) / 32f;

        /// <summary>A spot (foot, cells) where a piece of w x h cells may stand: its picture stays off the play square.</summary>
        public static bool ClearOfSquare(Vector2 foot, float w, float h, int cells)
        {
            const float gap = 0.25f;
            return foot.x + w * 0.5f < -gap || foot.x - w * 0.5f > cells + gap || foot.y > gap || foot.y + h < -cells - gap;
        }

        /// <summary>Builds the margin scenery of <paramref name="isl"/> under <paramref name="root"/>; false when the Island has no sheets.</summary>
        public static bool BuildMargin(Island isl, Transform root, int seed)
        {
            if (!Has(isl.islandKey)) return false;
            var decor = IslandDecor.For(isl.islandKey);
            var kinds = new Kind[3];
            for (int i = 0; i < 3; i++) kinds[i] = Load(isl.islandKey, i, decor?.rare);
            var shadow = Shadow();
            int n = Island.Cells;

            var full = new HashSet<Vector2Int>();
            foreach (var p in isl.coast.cellBounds.allPositionsWithin)
            {
                var tile = isl.coast.GetTile(p);
                if (tile != null && !(tile is CoastShapeTile)) full.Add(new Vector2Int(p.x, p.y));
            }
            bool Ground(float x0, float x1, float y0, float y1)
            {
                for (int x = Mathf.FloorToInt(x0); x <= Mathf.FloorToInt(x1); x++)
                    for (int y = Mathf.FloorToInt(y0); y <= Mathf.FloorToInt(y1); y++)
                        if (!full.Contains(new Vector2Int(x, y)) || x >= 0 && x < n && y <= -1 && y >= -n) return false;
                return true;
            }
            var margin = new List<Vector2Int>();
            foreach (var v in full) if (Ground(v.x - 0.5f, v.x + 1.5f, v.y - 0.5f, v.y + 1.5f)) margin.Add(v);
            if (margin.Count == 0) return true;
            margin.Sort((p, q) => p.y != q.y ? p.y.CompareTo(q.y) : p.x.CompareTo(q.x));

            var rng = new System.Random(seed ^ 0x3E11);
            float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
            var placed = new List<(Vector2 p, float r)>();
            bool Put(Vector2 at, int size)
            {
                var k = kinds[size];
                if (k == null) return false;
                // the foot needs firm ground around it, the picture stays off the play square
                float side = k.w * 0.5f * 0.85f;
                if (!Ground(at.x - side, at.x + side, at.y - 0.6f, at.y + 0.5f * k.radius) || !ClearOfSquare(new Vector2(Snap(at.x), Snap(at.y)), k.w, k.h, n)) return false;      // where it will stand: snapped
                // on a narrow coast a tall piece also needs land behind it, else its crown hangs over the sky
                if (size < 2 && !Ground(at.x - k.w * 0.4f, at.x + k.w * 0.4f, at.y, at.y + k.h * 0.85f)) return false;
                if (size < 2 && (Mathf.Abs(at.x - n * 0.5f) < PathStrip + k.w * 0.5f || Mathf.Abs(at.y + n * 0.5f) < PathStrip + k.h * 0.5f)) return false;
                foreach (var q in placed)
                {
                    float dx = q.p.x - at.x, dy = (q.p.y - at.y) * 1.5f, min = q.r + k.radius;      // 3/4 view: depth is shorter
                    if (size == 0 && q.r > 1f && Mathf.Abs(dx) < 2.6f && Mathf.Abs(dy) < 6f) return false;      // a tall piece never stands in front of another
                    if (dx * dx + dy * dy < min * min) return false;
                }
                // never a whole row of large pieces
                if (size == 0 && !IslandTextures.Pilot(isl.islandKey))
                {
                    int near = 0;
                    foreach (var q in placed) if (q.r > 1f && (q.p - at).sqrMagnitude < 11f * 11f) near++;
                    if (near >= 2) return false;
                }
                int f = k.Next(rng);
                if (f < 0) return false;
                k.left[f]--;
                placed.Add((at, k.radius));
                var sprite = k.art[f];
                var sr = new GameObject(size == 0 ? "Large" : size == 1 ? "Medium" : "Small").AddComponent<SpriteRenderer>();
                sr.transform.SetParent(root, false);
                sr.transform.localPosition = new Vector3(Snap(at.x), Snap(at.y - sprite.bounds.min.y), at.y * 0.001f);
                sr.sprite = sprite;
                sr.flipX = size == 2 && rng.NextDouble() < 0.5;      // the large art is lit from the upper left: never mirrored
                sr.sortingLayerName = "Ground";
                sr.sortingOrder = GroundOrder.MarginDecor;
                if (shadow != null)
                {
                    var sh = new GameObject("Shadow").AddComponent<SpriteRenderer>();
                    sh.transform.SetParent(sr.transform, false);
                    float w = k.foot[f] * (size == 2 ? 0.95f : 1.1f);
                    sh.transform.localPosition = new Vector3((sr.flipX ? -1f : 1f) * k.footAt[f] + w * 0.06f, sprite.bounds.min.y + 0.06f * k.h, 0.5f);      // behind every piece (z)
                    sh.transform.localScale = new Vector3(w / 2f, Mathf.Min(w * 0.9f, 1.9f) / 2f, 1f);
                    sh.sprite = shadow;
                    sh.sortingLayerName = "Ground";
                    sh.sortingOrder = GroundOrder.MarginDecor;
                }
                return true;
            }
            void Around(Vector2 c, int size, int count, float near, float far)
            {
                for (int i = 0, tries = 0; i < count && tries < count * 10; tries++)
                {
                    float a = R(0f, 2f * Mathf.PI), d = R(near, far);
                    if (Put(c + new Vector2(Mathf.Cos(a) * d, Mathf.Sin(a) * d * 0.55f), size)) i++;
                }
            }

            int want = Mathf.Max(6, margin.Count / CellsPerScene);
            var centres = new List<(Vector2 p, float r)>();
            for (int tries = 0; centres.Count < want && tries < want * 60; tries++)
            {
                var v = margin[rng.Next(margin.Count)];
                var c = new Vector2(v.x + R(0f, 1f), v.y + R(0f, 1f));
                // the large pieces first: they need the rare wide spots
                int main = centres.Count < want * 0.42f && tries < want * 30 ? 0 : centres.Count < want * 0.72f ? 1 : 2;
                while (main < 2 && (kinds[main] == null || kinds[main].Used)) main++;      // all its frames are rare and placed
                float clear = main == 0 ? 3.4f : main == 1 ? 2.6f : 2f;
                bool free = true;
                foreach (var q in centres) if ((q.p - c).magnitude < q.r + clear) { free = false; break; }
                if (!free) continue;
                if (main < 2 && !Put(c, main)) continue;
                centres.Add((c, clear));
                if (main == 0)
                {
                    if (rng.NextDouble() < 0.3) Around(c, 0, 1, 2.8f, 4f);
                    Around(c, 1, 1 + rng.Next(2), 2f, 3.4f);
                    Around(c, 2, 3 + rng.Next(3), 1.5f, 3.6f);
                }
                else if (main == 1) { if (rng.NextDouble() < 0.35) Around(c, 1, 1, 1.9f, 2.6f); Around(c, 2, 2 + rng.Next(3), 1.2f, 2.8f); }
                else Around(c, 2, 2 + rng.Next(4), 0f, 1.9f);
            }
            return true;
        }

        /// <summary>
        /// Small floor plants on the play square (the <c>floor</c> frames): loose groups by noise, never on <paramref name="busy"/>
        /// cells (fields, water, paths). Returns false when the Island has none (the old scatter strips are then used).
        /// </summary>
        public static bool BuildFloor(string biome, Tilemap map, HashSet<Vector2Int> busy, int seed)
        {
            var frames = IslandDecor.For(biome)?.floor;
            string path = Sheet(biome, 2);
            if (frames == null || frames.Length == 0 || !File.Exists(path)) return false;
            var art = IslandArtBuilder.Frames(path);
            var tiles = IslandDressingBuilder.SpriteTiles("Floor_" + biome, art);
            int n = Island.Cells;
            bool free = !IslandTextures.Pilot(biome);
            for (int y = -n; y <= -1; y++)
                for (int x = 0; x < n; x++)
                {
                    if (busy.Contains(new Vector2Int(x, y))) continue;
                    float g = IslandTextures.Noise(x / 5.5f, y / 5.5f, seed + 131);
                    float p = g > 0.66f ? 0.075f : g > 0.45f ? 0.012f : 0.003f;
                    // free: no lattice (seeds of neighbouring cells are related, plants came in rows), a little beside the cell's middle
                    var rng = new System.Random(free ? unchecked((int)IslandTextures.HashU(x, y, seed + 133)) : unchecked(seed + x * 73856093 ^ y * 19349663));
                    if (rng.NextDouble() >= p) continue;
                    // one kind per stretch of ground, sometimes another
                    int pick = (int)(IslandTextures.Noise(x / 9f, y / 9f, seed + 132) * 0.999f * frames.Length);
                    if (rng.NextDouble() < 0.3) pick = rng.Next(frames.Length);
                    var cell = new Vector3Int(x, y, 0);
                    map.SetTile(cell, tiles[frames[pick]]);
                    map.SetTileFlags(cell, TileFlags.None);
                    // the art's pivot is its foot: down to the cell's lower edge
                    map.SetTransformMatrix(cell, Matrix4x4.TRS(new Vector3(free ? Snap((float)rng.NextDouble() * 0.5f - 0.25f) : 0f, free ? Snap((float)rng.NextDouble() * 0.4f - 0.5f) : -0.5f, 0f), Quaternion.identity, new Vector3(rng.NextDouble() < 0.5 ? -1f : 1f, 1f, 1f)));
                }
            return true;
        }
    }
}
