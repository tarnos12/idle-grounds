using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using IdleGrounds.Game;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace IdleGrounds.Editor
{
    /// <summary>
    /// ART-SPEC §3.11: the artist paints seamless textures, this class cuts an Island's ground from them.
    /// <list type="bullet">
    /// <item><c>island_&lt;biome&gt;_tex_ground_256x256</c>: the floor (<see cref="BuildGround"/>), cut to the curved coast.</item>
    /// <item><c>island_&lt;biome&gt;_tex_patch_256x256</c>: large natural areas on the floor, organic outline.</item>
    /// <item><c>island_&lt;biome&gt;_tex_cliff_256x96</c>: the south cliff (<see cref="Cliff"/>), laid by arc length, used by CoastCurves.</item>
    /// <item><c>island_&lt;biome&gt;_tex_water_256x256</c>: open water (<see cref="BuildWater"/>), a curved shore round the same cells.</item>
    /// <item><c>zone_&lt;item&gt;_tex_128x128</c>: the generator fields (<see cref="BuildField"/>), one rounded area per field.</item>
    /// </list>
    /// Every pixel is sampled at its Island position (px modulo the texture size), so neighbouring cells always join and nothing repeats
    /// at 32 px. A cell fully inside an area uses a shared 32 px slice of the delivered texture; only the cells on an outline
    /// get composed pieces (one small atlas per Island). Everything follows from the painted coast and <see cref="Island.Cells"/>.
    /// An Island without a ground texture keeps its old tiles.
    /// </summary>
    public static class IslandTextures
    {
        const int P = CoastCurves.P;
        public const string Dir = "Assets/_Project/Art/Incoming/islands/";
        const string TileDir = IslandArtBuilder.TileDir + "/Textures";
        static readonly Regex Sliced = new Regex(@"_tex_(\d+)x(\d+)\.png$|_tex_(ground|patch|water)_(\d+)x(\d+)\.png$", RegexOptions.Compiled);

        public static string GroundPath(string biome) => $"{Dir}island_{biome}_tex_ground_256x256.png";
        public static string PatchPath(string biome) => $"{Dir}island_{biome}_tex_patch_256x256.png";
        public static string CliffPath(string biome) => $"{Dir}island_{biome}_tex_cliff_256x96.png";
        public static string WaterPath(string biome) => $"{Dir}island_{biome}_tex_water_256x256.png";
        public static string FieldPath(string item) => $"{Dir}zone_{item}_tex_128x128.png";

        /// <summary>The Island draws its ground from a delivered texture (its old fill, macro decals and edge lip are then not used).</summary>
        public static bool Has(string biome) => File.Exists(GroundPath(biome));
        public static bool HasField(string item) => !string.IsNullOrEmpty(item) && File.Exists(FieldPath(item));

        /// <summary>The pilot Islands, accepted as drawn: later changes to where patches, plants and scenery lie leave them alone.</summary>
        public static bool Pilot(string biome) => biome == "center" || biome == "mine";

        public static bool HasWater(string biome) => File.Exists(WaterPath(biome));

        /// <summary>Mean colour of the Island's ground texture (the base of its soft light / shade drifts), or <paramref name="other"/>.</summary>
        public static Color GroundMean(string biome, Color other)
        {
            var px = Has(biome) ? CoastCurves.ReadPng(GroundPath(biome), out _, out _) : null;
            if (px == null) return other;
            float r = 0f, g = 0f, b = 0f;
            foreach (var c in px) { r += c.r; g += c.g; b += c.b; }
            float k = 1f / (255f * px.Length);
            return new Color(r * k, g * k, b * k, 1f);
        }

        /// <summary>A texture that is drawn in 32 px slices (ArtIntake leaves its sprites to <see cref="Import"/>).</summary>
        public static bool IsSliced(string assetPath) => assetPath.StartsWith(Dir, System.StringComparison.OrdinalIgnoreCase) && Sliced.IsMatch(assetPath);

        /// <summary>Import rules of a sliced texture: PPU 32, Point, Repeat (so a slice at the border blends into the opposite side), one
        /// sprite per cell named <c>&lt;file&gt;_&lt;column&gt;_&lt;row from the bottom&gt;</c>.</summary>
        public static void Import(TextureImporter ti, string assetPath)
        {
            var m = Regex.Match(assetPath, @"_(\d+)x(\d+)\.png$");
            int w = int.Parse(m.Groups[1].Value), h = int.Parse(m.Groups[2].Value);
            ti.textureType = TextureImporterType.Sprite;
            ti.spritePixelsPerUnit = P;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.sRGBTexture = true;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.spriteImportMode = SpriteImportMode.Multiple;
            var st = new TextureImporterSettings();
            ti.ReadTextureSettings(st);
            st.spriteMeshType = SpriteMeshType.FullRect;
            st.spriteGenerateFallbackPhysicsShape = false;
            ti.SetTextureSettings(st);
            string bn = Path.GetFileNameWithoutExtension(assetPath);
            var list = new List<SpriteMetaData>();
            for (int y = 0; y < h / P; y++)
                for (int x = 0; x < w / P; x++)
                    list.Add(new SpriteMetaData { name = $"{bn}_{x}_{y}", rect = new Rect(x * P, y * P, P, P), alignment = (int)SpriteAlignment.Center, pivot = new Vector2(0.5f, 0.5f) });
#pragma warning disable CS0618
            ti.spritesheet = list.ToArray();
#pragma warning restore CS0618
        }

        /// <summary>After new §3.11 art: re-cuts cliff, coast edges, ground, fields and scenery of every Island that has any (coasts,
        /// positions and the other Islands stay as they are). Then save the scene.</summary>
        [MenuItem("Idle Grounds/World/Rebuild Textured Islands")]
        public static void RebuildMenu()
        {
            var cfg = AssetDatabase.LoadAssetAtPath<IdleGrounds.Game.Data.GameDatabase>("Assets/_Project/Data/GameDatabase.asset").BuildConfig();
            var keys = new List<string>();
            foreach (var key in WorldBuilder.SpecKeys())
            {
                bool any = Has(key) || IslandProps.Has(key) || File.Exists(CliffPath(key));
                var def = cfg.Region(key);
                if (def != null) foreach (var g in def.generators) any |= HasField(g.item);
                if (any) keys.Add(key);
            }
            IslandPrefabs.Only = keys;
            try
            {
                using (IslandPrefabs.Edit())
                    foreach (var isl in Object.FindObjectsByType<Island>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                        if (keys.Contains(isl.islandKey) && isl.name == "Island_" + isl.islandKey) IslandCoastBuilder.RebuildDerived(isl);
            }
            finally { IslandPrefabs.Only = null; }
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            Debug.Log("[IdleGrounds] Textured Islands rebuilt: " + string.Join(", ", keys));
        }

        // ------------------------------------------------------------------ noise

        internal static uint HashU(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)seed * 0x9E3779B1u ^ (uint)x * 0x85EBCA77u ^ (uint)y * 0xC2B2AE3Du;
                h ^= h >> 15; h *= 0x2C1B3C6Du; h ^= h >> 12; h *= 0x297A2D39u; h ^= h >> 15;
                return h;
            }
        }
        static float H01(int x, int y, int seed) => (HashU(x, y, seed) & 0xFFFFFF) / (float)0x1000000;

        /// <summary>Smooth value noise, 0-1.</summary>
        public static float Noise(float x, float y, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx); fy = fy * fy * (3f - 2f * fy);
            return Mathf.Lerp(Mathf.Lerp(H01(x0, y0, seed), H01(x0 + 1, y0, seed), fx), Mathf.Lerp(H01(x0, y0 + 1, seed), H01(x0 + 1, y0 + 1, seed), fx), fy);
        }

        /// <summary>Noise whose octaves each lie on their own turned lattice, so no outline runs along the cell grid.</summary>
        static float Turned(float x, float y, float deg, float size, int seed)
        {
            float a = deg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a);
            return Noise((x * c - y * s) / size, (x * s + y * c) / size, seed);
        }

        // ------------------------------------------------------------------ textures

        /// <summary>A seamless texture: pixels by Island px (x right, y up), a height (-1..1, from the local brightness) for frayed
        /// outlines, and one tile per 32 px slice.</summary>
        public sealed class Tex
        {
            public readonly int w, h;
            readonly Color32[] px;
            readonly float[] height;
            Tile[] slices;
            readonly string path;

            Tex(string path, Color32[] px, int w, int h)
            {
                this.path = path; this.px = px; this.w = w; this.h = h;
                float mean = 0f;
                height = new float[px.Length];
                for (int i = 0; i < px.Length; i++) { height[i] = (px[i].r * 0.3f + px[i].g * 0.59f + px[i].b * 0.11f) / 255f; mean += height[i]; }
                mean /= px.Length;
                float dev = 0f;
                for (int i = 0; i < px.Length; i++) { height[i] -= mean; dev += Mathf.Abs(height[i]); }
                dev = Mathf.Max(1e-4f, dev / px.Length);
                for (int i = 0; i < px.Length; i++) height[i] = Mathf.Clamp(height[i] / (2.5f * dev), -1f, 1f);
            }

            public static Tex Load(string path)
            {
                var px = CoastCurves.ReadPng(path, out int w, out int h);
                return px == null || w % P != 0 || h % P != 0 ? null : new Tex(path, px, w, h);
            }

            static int Mod(int a, int n) { int r = a % n; return r < 0 ? r + n : r; }
            int At(int gx, int gy) => Mod(gy, h) * w + Mod(gx, w);
            public Color32 Sample(int gx, int gy) => px[At(gx, gy)];
            public float Height(int gx, int gy) => height[At(gx, gy)];

            /// <summary>The shared tile of a cell that lies wholly inside the area.</summary>
            public Tile Slice(int cx, int cy)
            {
                if (slices == null) slices = SliceTiles(path, w / P, h / P);
                return slices[Mod(cy, h / P) * (w / P) + Mod(cx, w / P)];
            }
        }

        static Tile[] SliceTiles(string path, int nx, int ny)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            var sprites = new Dictionary<string, Sprite>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path)) if (o is Sprite s) sprites[s.name] = s;
            Directory.CreateDirectory(TileDir);
            string tp = $"{TileDir}/{name}.asset";
            var main = AssetDatabase.LoadMainAssetAtPath(tp) as Tile;
            if (main == null)
            {
                main = ScriptableObject.CreateInstance<Tile>();
                main.name = name;
                main.colliderType = Tile.ColliderType.None;
                AssetDatabase.CreateAsset(main, tp);
            }
            var have = new Dictionary<string, Tile>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(tp)) if (o is Tile t && o != main) have[t.name] = t;
            var res = new Tile[nx * ny];
            bool dirty = false;
            for (int y = 0; y < ny; y++)
                for (int x = 0; x < nx; x++)
                {
                    string key = $"{name}_{x}_{y}";
                    if (!sprites.TryGetValue(key, out var sp)) { Debug.LogError("[IdleGrounds] No slice " + key + " - reimport " + path); continue; }
                    if (!have.TryGetValue(key, out var t))
                    {
                        t = ScriptableObject.CreateInstance<Tile>();
                        t.name = key; t.colliderType = Tile.ColliderType.None; t.flags = TileFlags.None;
                        AssetDatabase.AddObjectToAsset(t, main);
                        dirty = true;
                    }
                    if (t.sprite != sp) { t.sprite = sp; EditorUtility.SetDirty(t); dirty = true; }
                    res[y * nx + x] = t;
                }
            if (dirty) { EditorUtility.SetDirty(main); AssetDatabase.SaveAssets(); }
            return res;
        }

        // ------------------------------------------------------------------ painting

        /// <summary>Composed outline pieces of one Island, laid as tiles when the atlas is written (<see cref="Lay"/>).</summary>
        public sealed class Pieces
        {
            readonly string atlas;
            readonly Dictionary<ulong, CoastCurves.Piece> pieces = new Dictionary<ulong, CoastCurves.Piece>();
            readonly List<(Tilemap map, Vector3Int cell, ulong h)> at = new List<(Tilemap, Vector3Int, ulong)>();
            public Pieces(string atlas) { this.atlas = atlas; }
            public int Count => pieces.Count;

            public void Add(Tilemap map, int cx, int cy, Color32[] px)
            {
                ulong h = CoastCurves.ContentHash(px);
                if (!pieces.ContainsKey(h)) pieces[h] = new CoastCurves.Piece { key = "t" + h.ToString("X16"), px = px };
                at.Add((map, new Vector3Int(cx, cy, 0), h));
            }

            public void Lay()
            {
                if (pieces.Count == 0) return;
                var tiles = CoastCurves.Atlas(atlas, P, P, 0.5f, new List<CoastCurves.Piece>(pieces.Values));
                foreach (var (map, cell, h) in at) if (tiles.TryGetValue(pieces[h].key, out var t)) map.SetTile(cell, t);
            }
        }

        static Color32 Mul(Color32 c, float k) => new Color32((byte)Mathf.Clamp(c.r * k, 0, 255), (byte)Mathf.Clamp(c.g * k, 0, 255), (byte)Mathf.Clamp(c.b * k, 0, 255), 255);

        /// <summary>
        /// Draws an area given by <paramref name="inside"/> (signed distance in px at an Island px, above 0 = inside) over the cells
        /// x0..x1, y0..y1: full cells take a slice of <paramref name="tex"/>, outline cells a composed piece. The outline is
        /// frayed by up to <paramref name="fray"/> px along the texture's own shapes (tufts, chips, leaves reach out).
        /// </summary>
        static void Area(Tilemap map, Pieces pieces, Tex tex, System.Func<float, float, float> inside, int x0, int y0, int x1, int y1, float fray, int seed,
            System.Func<float, Color32, Color32> shade = null)
        {
            float reach = fray + 24f;      // half a cell diagonal + the fray: beyond it a cell is wholly in or out
            for (int cy = y0; cy <= y1; cy++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    float mid = inside(cx * P + 16f, cy * P + 16f);
                    if (mid < -reach) continue;
                    if (mid > reach + 4f) { map.SetTile(new Vector3Int(cx, cy, 0), tex.Slice(cx, cy)); continue; }
                    var px = new Color32[P * P];
                    int n = 0;
                    for (int y = 0; y < P; y++)
                        for (int x = 0; x < P; x++)
                        {
                            int gx = cx * P + x, gy = cy * P + y;
                            float d = inside(gx + 0.5f, gy + 0.5f);
                            float h = 0.55f * (Noise(gx / 4.3f, gy / 3.1f, seed + 5) * 2f - 1f) + 0.45f * tex.Height(gx, gy);
                            d += h * fray;
                            if (d <= 0f) continue;
                            var c = tex.Sample(gx, gy);
                            px[y * P + x] = shade != null ? shade(d, c) : c;
                            n++;
                        }
                    if (n == P * P && shade == null) map.SetTile(new Vector3Int(cx, cy, 0), tex.Slice(cx, cy));
                    else if (n > 0) pieces.Add(map, cx, cy, px);
                }
        }

        /// <summary>
        /// The floor of a textured Island: <c>TexGround</c> (order <see cref="GroundOrder.Value"/>) over the play square and the
        /// whole coast, its rim cut along the coast curve with a ragged lip of 1-3 px over the cliff, and <c>TexPatch</c>, the second surface in
        /// large natural areas. The old fill tilemaps stay as data (land mask, shadows) but are not drawn.
        /// </summary>
        public static void BuildGround(Transform root, Island isl, System.Func<Transform, string, int, Tilemap> newMap, int seed)
        {
            string biome = isl.islandKey;
            var ground = Tex.Load(GroundPath(biome));
            if (ground == null) { Debug.LogError("[IdleGrounds] Bad texture size: " + GroundPath(biome)); return; }
            var land = CoastCurves.Map.Read(isl.coast, Island.Cells);
            var map = newMap(root, "TexGround", GroundOrder.Value);
            var pieces = new Pieces("tex_ground_" + biome);

            // rim cells: every curved cell and its neighbours (the lip may reach into the next cell)
            var rim = new HashSet<Vector2Int>();
            foreach (var c in land.geo.Keys)
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) rim.Add(new Vector2Int(c.x + dx, c.y + dy));
            foreach (var c in land.solid) if (!rim.Contains(c)) map.SetTile(new Vector3Int(c.x, c.y, 0), ground.Slice(c.x, c.y));
            foreach (var c in rim)
            {
                var px = new Color32[P * P];
                int n = 0;
                bool plain = true;
                for (int y = 0; y < P; y++)
                    for (int x = 0; x < P; x++)
                    {
                        int gx = c.x * P + x, gy = c.y * P + y;
                        bool on = land.PixelLand(gx, gy);
                        var col = ground.Sample(gx, gy);
                        if (land.Nearest(new Vector2(gx + 0.5f, gy + 0.5f), 1, out _, out var nrm, out float dist) && dist < 8f)
                        {
                            float south = Mathf.Clamp01(-nrm.y * 1.6f);                                  // the lip hangs further over the cliff
                            float lip = 0.8f + (0.8f + 2.4f * south) * Noise(gx / 2.7f, gy / 2.7f, seed + 17);
                            float d = (on ? dist : -dist) + lip;                                         // px from the lip's outer edge
                            if (d <= 0f) continue;
                            if (d < 1f) { col = Mul(col, 0.5f); plain = false; }                          // thin dark outline, as on the props
                            else if (d < 2.6f) { col = Mul(col, nrm.y > 0.35f ? 1.14f : 0.84f); plain = false; }      // lit north rim, shaded elsewhere
                        }
                        else if (!on) continue;
                        px[y * P + x] = new Color32(col.r, col.g, col.b, 255);
                        n++;
                    }
                if (n == P * P && plain) map.SetTile(new Vector3Int(c.x, c.y, 0), ground.Slice(c.x, c.y));
                else if (n > 0) pieces.Add(map, c.x, c.y, px);
            }

            var patch = File.Exists(PatchPath(biome)) ? Tex.Load(PatchPath(biome)) : null;
            if (patch != null) BuildPatches(newMap(root, "TexPatch", GroundOrder.Overlay), pieces, patch, land, seed, !Pilot(biome));
            pieces.Lay();
            Debug.Log($"[IdleGrounds] {biome}: ground from textures, {pieces.Count} outline pieces");
        }

        /// <summary>Share of the noise range above which the second surface lies (about a third of the floor).</summary>
        const float PatchLevel = 0.555f;
        const float PatchFray = 7f;
        /// <summary>Share of the land the second surface takes where the level follows the Island (before it thins out at the coast).</summary>
        const float PatchShare = 0.42f;

        static void BuildPatches(Tilemap map, Pieces pieces, Tex patch, CoastCurves.Map land, int seed, bool free)
        {
            // free: the outline is bent by a second noise (no long straight sides), the areas take the same share of every Island
            // and keep an uneven distance to the coast, so no ring of plain ground runs along it
            // distance (cells, up to 6) of every cell to the sky: the areas close before the coast, at an uneven distance
            int w = land.x1 - land.x0 + 3, h = land.y1 - land.y0 + 3, ox = land.x0 - 1, oy = land.y0 - 1;
            var dist = new float[w, h];
            const int R = 6;
            for (int i = 0; i < w; i++)
                for (int j = 0; j < h; j++)
                {
                    var c = new Vector2Int(ox + i, oy + j);
                    if (!land.solid.Contains(c) || land.geo.ContainsKey(c)) continue;
                    float best = R;
                    for (int dx = -R; dx <= R; dx++)
                        for (int dy = -R; dy <= R; dy++)
                        {
                            float d = Mathf.Sqrt(dx * dx + dy * dy);
                            if (d >= best) continue;
                            var q = new Vector2Int(c.x + dx, c.y + dy);
                            if (!land.solid.Contains(q) || land.geo.ContainsKey(q)) best = d;
                        }
                    dist[i, j] = best;
                }
            float Coast(float x, float y)      // bilinear, cells
            {
                x -= ox + 0.5f; y -= oy + 0.5f;
                int i = Mathf.Clamp(Mathf.FloorToInt(x), 0, w - 2), j = Mathf.Clamp(Mathf.FloorToInt(y), 0, h - 2);
                float fx = Mathf.Clamp01(x - i), fy = Mathf.Clamp01(y - j);
                return Mathf.Lerp(Mathf.Lerp(dist[i, j], dist[i + 1, j], fx), Mathf.Lerp(dist[i, j + 1], dist[i + 1, j + 1], fx), fy);
            }
            float N(float x, float y)
            {
                if (free)
                {
                    float wx = (Turned(x, y, 41f, 5.3f, seed + 404) - 0.5f) * 5f + (Turned(x, y, 11f, 1.9f, seed + 405) - 0.5f) * 1.5f;
                    float wy = (Turned(x, y, -37f, 5.3f, seed + 406) - 0.5f) * 5f + (Turned(x, y, 52f, 1.9f, seed + 407) - 0.5f) * 1.5f;
                    x += wx; y += wy;
                }
                return 0.62f * Turned(x, y, 27f, 12f, seed + 311) + 0.28f * Turned(x, y, 63f, 6.1f, seed + 342) + 0.10f * Turned(x, y, -20f, 2.9f, seed + 373);
            }
            float level = PatchLevel;
            if (free)
            {
                var all = new List<float>();
                foreach (var c in land.solid) all.Add(N(c.x + 0.5f, c.y + 0.5f));
                all.Sort();
                level = all[(int)(all.Count * (1f - PatchShare))];
            }
            float V(float x, float y)          // cells
            {
                float from = free ? 0.8f + 4f * Turned(x, y, 19f, 6.7f, seed + 408) : 1.4f;
                float edge = Mathf.Clamp01((Coast(x, y) - from) / 3.5f);
                return N(x, y) - level - (1f - edge) * 0.55f;      // never on the rim or in the sky
            }
            float Inside(float gx, float gy)   // ~px: value over its slope
            {
                float x = gx / P, y = gy / P, v = V(x, y);
                const float e = 0.2f;
                float sx = (V(x + e, y) - V(x - e, y)) / (2f * e), sy = (V(x, y + e) - V(x, y - e)) / (2f * e);
                return v / Mathf.Max(0.02f, Mathf.Sqrt(sx * sx + sy * sy)) * P;
            }
            Area(map, pieces, patch, Inside, land.x0, land.y0, land.x1, land.y1, free ? 12f : PatchFray, seed + 900);
        }

        const int WaterFrames = 4;
        const float WaterFps = 2.5f;

        static Color32 Mix(Color32 a, Color32 b, float k) => new Color32((byte)Mathf.Lerp(a.r, b.r, k), (byte)Mathf.Lerp(a.g, b.g, k), (byte)Mathf.Lerp(a.b, b.b, k), 255);

        /// <summary>
        /// Open water over <paramref name="cells"/> (unchanged: the curve stays within about half a cell of their outline): the delivered
        /// texture in a slow <see cref="WaterFrames"/>-frame sway, a smooth shore with a wet mud bank (seen from the front on the far side,
        /// 3/4 view) and a shallow band. One Tilemap <c>Water</c> of animated tiles; inner cells share the texture's slices.
        /// </summary>
        public static void BuildWater(Transform root, string biome, ICollection<Vector2Int> cells, System.Func<Transform, string, int, Tilemap> newMap, HashSet<Vector2Int> covered, int seed)
        {
            var tex = Tex.Load(WaterPath(biome));
            if (tex == null || cells.Count == 0) { Debug.LogError("[IdleGrounds] No water for " + biome); return; }
            var set = new HashSet<Vector2Int>(cells);
            int x0 = int.MaxValue, x1 = int.MinValue, y0 = int.MaxValue, y1 = int.MinValue;
            foreach (var c in set) { x0 = Mathf.Min(x0, c.x); x1 = Mathf.Max(x1, c.x); y0 = Mathf.Min(y0, c.y); y1 = Mathf.Max(y1, c.y); }
            x0 -= 2; y0 -= 2; x1 += 2; y1 += 2;

            // the cell mask, blurred: half height is a curve along the old cell outline
            const float S = 1.15f;
            const int R = 3;
            float Fill(float x, float y)
            {
                int cx = Mathf.FloorToInt(x), cy = Mathf.FloorToInt(y);
                float a = 0f, w = 0f;
                for (int dy = -R; dy <= R; dy++)
                    for (int dx = -R; dx <= R; dx++)
                    {
                        float ex = cx + dx + 0.5f - x, ey = cy + dy + 0.5f - y, g = Mathf.Exp(-(ex * ex + ey * ey) / (2f * S * S));
                        w += g;
                        if (set.Contains(new Vector2Int(cx + dx, cy + dy))) a += g;
                    }
                return a / w + (Turned(x, y, 31f, 2.3f, seed + 61) - 0.5f) * 0.14f;
            }
            // on a half-cell-fine grid first (Fill is slow), then bilinear: value - 0.5 at Island cells
            const int Q = 4;
            int gw = (x1 - x0 + 1) * Q + 1, gh = (y1 - y0 + 1) * Q + 1;
            var grid = new float[gw, gh];
            for (int i = 0; i < gw; i++) for (int j = 0; j < gh; j++) grid[i, j] = Fill(x0 + i / (float)Q, y0 + j / (float)Q) - 0.5f;
            float V(float x, float y)
            {
                x = Mathf.Clamp((x - x0) * Q, 0f, gw - 1.001f); y = Mathf.Clamp((y - y0) * Q, 0f, gh - 1.001f);
                int i = (int)x, j = (int)y;
                return Mathf.Lerp(Mathf.Lerp(grid[i, j], grid[i + 1, j], x - i), Mathf.Lerp(grid[i, j + 1], grid[i + 1, j + 1], x - i), y - j);
            }
            // px to the shore (water inside > 0) and how far the shore there faces south (the far bank)
            float Shore(float gx, float gy, out float far)
            {
                float x = gx / P, y = gy / P, v = V(x, y);
                const float e = 0.3f;
                float sx = (V(x + e, y) - V(x - e, y)) / (2f * e), sy = (V(x, y + e) - V(x, y - e)) / (2f * e), s = Mathf.Sqrt(sx * sx + sy * sy);
                far = s < 1e-4f ? 0f : Mathf.Clamp01(-sy / s);
                return Mathf.Clamp(v / Mathf.Max(0.12f, s), -3f, 3f) * P;
            }
            Color32 Water(int gx, int gy, int f)      // rows and columns sway by a pixel or two: a closed loop, seamless like the texture
            {
                float t = f / (float)WaterFrames;
                int dx = Mathf.RoundToInt(1.6f * Mathf.Sin(2f * Mathf.PI * (gy / 64f + t))), dy = Mathf.RoundToInt(1.1f * Mathf.Sin(2f * Mathf.PI * (gx / 128f - t)));
                return tex.Sample(gx + dx, gy + dy);
            }
            Color32 mud = new Color32(0x45, 0x3D, 0x2A, 255), wet = new Color32(0x2C, 0x2A, 0x20, 255), dark = new Color32(0x1D, 0x3C, 0x42, 255), shallow = new Color32(0x6E, 0x8C, 0x68, 255), rim = new Color32(0x9C, 0xB8, 0xA4, 255);

            var pieces = new Dictionary<ulong, CoastCurves.Piece>();
            string Key(Color32[] px) { ulong h = CoastCurves.ContentHash(px); if (!pieces.ContainsKey(h)) pieces[h] = new CoastCurves.Piece { key = "w" + h.ToString("X16"), px = px }; return pieces[h].key; }
            var byName = new Dictionary<string, string[]>();
            var at = new List<(Vector3Int cell, string tile)>();
            int nx = tex.w / P, ny = tex.h / P;
            for (int cy = y0; cy <= y1; cy++)
                for (int cx = x0; cx <= x1; cx++)
                {
                    float mid = Shore(cx * P + 16f, cy * P + 16f, out _);
                    if (mid < -40f) continue;
                    bool deep = mid > 62f;
                    string name = deep ? $"deep_{((cx % nx) + nx) % nx}_{((cy % ny) + ny) % ny}" : $"shore_{cx - x0}_{cy - y0}";
                    if (!byName.ContainsKey(name))
                    {
                        var frames = new string[WaterFrames];
                        bool any = false;
                        for (int f = 0; f < WaterFrames; f++)
                        {
                            var px = new Color32[P * P];
                            for (int y = 0; y < P; y++)
                                for (int x = 0; x < P; x++)
                                {
                                    int gx = cx * P + x, gy = cy * P + y;
                                    if (deep) { px[y * P + x] = Water(gx, gy, f); any = true; continue; }
                                    float d = Shore(gx + 0.5f, gy + 0.5f, out float far), grain = Noise(gx / 2.3f, gy / 2.3f, seed + 71), slow = Noise(gx / 9f, gy / 9f, seed + 72);
                                    float bank = 2.5f + 6.5f * slow + 3f * (grain - 0.5f);      // uneven mud strip on land
                                    if (d < -bank) continue;
                                    any = true;
                                    Color32 c;
                                    float face = 7f * Mathf.Clamp01((far - 0.15f) / 0.85f) * (0.75f + 0.5f * slow);              // the far bank's front
                                    if (d < 0f) c = Mul(Mix(mud, wet, Mathf.Clamp01(1f + d / bank) * 0.7f), 0.9f + 0.22f * grain);
                                    else if (d < face) c = Mul(mud, d < 1f ? 1.25f : 0.95f - 0.3f * d / face + 0.25f * (grain - 0.5f));
                                    else
                                    {
                                        float w = d - face;
                                        c = Water(gx, gy, f);
                                        if (w < 1.2f) c = face > 1f ? dark : rim;
                                        else if (w < 4f && face > 1f) c = Mix(c, dark, 0.6f);
                                        else
                                        {
                                            float k = 1f - (w + 7f * (slow - 0.5f) + 3f * (grain - 0.5f)) / 26f;      // the ground shows through, in three steps
                                            k = k <= 0f ? 0f : k < 0.3f ? 0.1f : k < 0.65f ? 0.2f : 0.34f;
                                            if (k > 0f) c = Mix(c, shallow, k);
                                        }
                                    }
                                    px[y * P + x] = new Color32(c.r, c.g, c.b, 255);
                                }
                            frames[f] = Key(px);
                        }
                        byName[name] = any ? frames : null;
                    }
                    if (byName[name] == null) continue;
                    at.Add((new Vector3Int(cx, cy, 0), name));
                    covered.Add(new Vector2Int(cx, cy));
                }

            var tiles = CoastCurves.Atlas("tex_water_" + biome, P, P, 0.5f, new List<CoastCurves.Piece>(pieces.Values));
            string tp = $"{TileDir}/water_{biome}.asset";
            Directory.CreateDirectory(TileDir);
            var main = AssetDatabase.LoadMainAssetAtPath(tp) as Tile;
            if (main == null)
            {
                main = ScriptableObject.CreateInstance<Tile>();
                main.name = "water_" + biome;
                main.colliderType = Tile.ColliderType.None;
                AssetDatabase.CreateAsset(main, tp);
            }
            var have = new Dictionary<string, AnimatedTile>();
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(tp)) if (o is AnimatedTile a) have[a.name] = a;
            var anim = new Dictionary<string, AnimatedTile>();
            foreach (var kv in byName)
            {
                if (kv.Value == null) continue;
                if (!have.TryGetValue(kv.Key, out var t))
                {
                    t = ScriptableObject.CreateInstance<AnimatedTile>();
                    t.name = kv.Key;
                    AssetDatabase.AddObjectToAsset(t, main);
                }
                have.Remove(kv.Key);
                t.m_AnimatedSprites = System.Array.ConvertAll(kv.Value, k => tiles[k].sprite);
                t.m_MinSpeed = t.m_MaxSpeed = WaterFps;
                t.m_AnimationStartFrame = 0;
                t.m_TileColliderType = Tile.ColliderType.None;
                EditorUtility.SetDirty(t);
                anim[kv.Key] = t;
            }
            foreach (var t in have.Values) Object.DestroyImmediate(t, true);
            EditorUtility.SetDirty(main);
            AssetDatabase.SaveAssets();
            var map = newMap(root, "Water", GroundOrder.Water);
            map.animationFrameRate = 1f;
            foreach (var (cell, tile) in at) map.SetTile(cell, anim[tile]);
            Debug.Log($"[IdleGrounds] {biome}: water, {at.Count} cells, {pieces.Count} pieces");
        }

        /// <summary>How far (px) a field's material reaches out of its outline: leaves scatter, clay and water hold together.</summary>
        static float FieldFray(string item) => item == "wood" ? 15f : item == "stone" ? 11f : item == "sand" ? 8f : item == "water" ? 3f : 6f;

        /// <summary>A generator field as one natural area: its zone rectangle rounded off, the outline swinging by about a cell.</summary>
        public static void BuildField(Tilemap map, Pieces pieces, string item, int r0, int c0, int r1, int c1, int seed)
        {
            var tex = Tex.Load(FieldPath(item));
            if (tex == null) { Debug.LogError("[IdleGrounds] Bad texture size: " + FieldPath(item)); return; }
            float cx = (c0 + c1 + 1) * 0.5f, cy = -(r0 + r1 + 1) * 0.5f;
            float hx = (c1 - c0 + 1) * 0.5f + 1.1f, hy = (r1 - r0 + 1) * 0.5f + 1.1f;
            float Inside(float gx, float gy)
            {
                float x = gx / P, y = gy / P;
                float dx = Mathf.Abs(x - cx) / hx, dy = Mathf.Abs(y - cy) / hy;
                float k = Mathf.Pow(Mathf.Pow(dx, 2.4f) + Mathf.Pow(dy, 2.4f), 1f / 2.4f);
                // slow bays and capes plus a little unrest; the lattices are turned, so no stretch runs along the grid
                float swing = (0.72f * Turned(x, y, 31f, 4.1f, seed + 41) + 0.28f * Turned(x, y, -23f, 1.7f, seed + 42) - 0.5f) * 4.4f;
                return ((1f - k) * Mathf.Min(hx, hy) + swing) * P;
            }
            System.Func<float, Color32, Color32> shade = null;
            if (item == "water")      // a pool lies lower than the ground: pale wet rim, then a dark bank
                shade = (d, c) => d < 1.5f ? new Color32(0xC9, 0xDC, 0xE4, 255) : d < 4f ? Mul(c, 0.66f) : d < 7f ? Mul(c, 0.84f) : new Color32(c.r, c.g, c.b, 255);
            Area(map, pieces, tex, Inside, c0 - 5, -r1 - 6, c1 + 5, -r0 + 4, FieldFray(item), seed + 77, shade);
        }

        // ------------------------------------------------------------------ cliff

        /// <summary>
        /// The south cliff texture by arc length. The picture is 8 cells wide, so its landmarks (a ledge, a post) would come back every 8
        /// cells: along the coast the texture is cut into stretches of 110-260 px, each continued at another column
        /// whose neighbourhood looks the same (the best of all column pairs), so the joints do not show.
        /// </summary>
        public sealed class Cliff
        {
            const int W = 256, H = 96, Near = 4;
            readonly Color32[] px;
            readonly int seed;
            readonly (int to, float cost)[] jump = new (int, float)[W];
            readonly Dictionary<int, List<(float u, int col)>> chains = new Dictionary<int, List<(float, int)>>();

            Cliff(Color32[] px, int seed)
            {
                this.px = px; this.seed = seed;
                var col = new float[W, W];
                for (int a = 0; a < W; a++)
                    for (int b = 0; b < W; b++)
                    {
                        float s = 0f;
                        for (int y = 0; y < H; y += 2)
                        {
                            Color32 p = px[y * W + a], q = px[y * W + b];
                            s += p.a == 0 && q.a == 0 ? 0f : p.a == 0 || q.a == 0 ? 140f : Mathf.Abs(p.r - q.r) + Mathf.Abs(p.g - q.g) + Mathf.Abs(p.b - q.b);
                        }
                        col[a, b] = s;
                    }
                for (int a = 0; a < W; a++)
                {
                    jump[a] = (a, float.MaxValue);
                    for (int b = 0; b < W; b++)
                    {
                        int apart = Mathf.Abs(a - b); apart = Mathf.Min(apart, W - apart);
                        if (apart < 48) continue;
                        float s = 0f;
                        for (int k = -Near; k < Near; k++) s += col[(a + k) & (W - 1), (b + k) & (W - 1)];
                        if (s < jump[a].cost) jump[a] = (b, s);
                    }
                }
            }

            /// <summary>Null when the Island has no cliff texture.</summary>
            public static Cliff Load(string biome, int seed)
            {
                var px = CoastCurves.ReadPng(CliffPath(biome), out int w, out int h);
                return px == null || w != W || h != H ? null : new Cliff(px, seed);
            }

            List<(float u, int col)> Chain(int ch)
            {
                if (chains.TryGetValue(ch, out var l)) return l;
                l = new List<(float, int)>();
                float u = -64f;
                int at = (int)(HashU(ch, 1, seed) & (W - 1));
                for (int k = 0; u < 20000f; k++)
                {
                    l.Add((u, at));
                    int lo = 110 + (int)(HashU(ch, k, seed + 3) % 60u), best = lo;
                    for (int n = lo; n < lo + 90; n++) if (jump[(at + n) & (W - 1)].cost < jump[(at + best) & (W - 1)].cost) best = n;
                    u += best;
                    at = jump[(at + best) & (W - 1)].to;
                }
                return chains[ch] = l;
            }

            /// <summary>The pixel <paramref name="row"/> px under the cliff's top, <paramref name="u"/> px along coast chain <paramref name="ch"/>.</summary>
            public Color32 Sample(int ch, float u, int row)
            {
                var l = Chain(ch);
                int lo = 0, hi = l.Count - 1;
                while (lo < hi) { int m = (lo + hi + 1) >> 1; if (l[m].u <= u) lo = m; else hi = m - 1; }
                int x = (l[lo].col + Mathf.FloorToInt(u - l[lo].u)) & (W - 1);
                var c = px[(H - 1 - Mathf.Clamp(row, 0, H - 1)) * W + x];
                float under = row < 6 ? 1f : row < 9 ? 0.62f : row < 13 ? 0.8f : 1f;      // the lip's shadow on the rock
                return c.a == 0 || under == 1f ? c : new Color32((byte)(c.r * under), (byte)(c.g * under), (byte)(c.b * under), c.a);
            }

            const int SideTop = 14, SideRows = 58, SideW = 20, Join = 5;
            readonly Dictionary<bool, List<int>> sides = new Dictionary<bool, List<int>>();

            /// <summary>
            /// The same rock on a W / E face, seen edge-on: <paramref name="depth"/> px out from the land at Island row <paramref name="gy"/>. Upright
            /// windows of the picture are stacked, each the best continuation of the one above it (of every column), with a ragged joint.
            /// </summary>
            public Color32 Side(bool east, int depth, int gy)
            {
                if (!sides.TryGetValue(east, out var l)) sides[east] = l = new List<int> { (int)(HashU(east ? 3 : 2, 5, seed) % (uint)W) };
                int down = 4096 - gy, k = down / SideRows, r = down % SideRows;      // any Island row: gy is far below 4096
                while (l.Count <= k)
                {
                    int last = l[l.Count - 1], best = 0;
                    float cost = float.MaxValue;
                    for (int b = 0; b < W; b++)
                    {
                        int apart = Mathf.Abs(b - last); apart = Mathf.Min(apart, W - apart);
                        if (apart < 24) continue;
                        float s = (HashU(b, l.Count, seed + 9) & 255) * 2f;
                        for (int y = 0; y < Join; y++) for (int x = 0; x < SideW; x++) { Color32 p = At(last + x, SideTop + SideRows + y), q = At(b + x, SideTop + y); s += Mathf.Abs(p.r - q.r) + Mathf.Abs(p.g - q.g) + Mathf.Abs(p.b - q.b); }
                        if (s < cost) { cost = s; best = b; }
                    }
                    l.Add(best);
                }
                int d = east ? depth : SideW - 1 - depth;
                bool above = k > 0 && r < (int)(HashU(depth / 2, k, seed + 13) % Join);
                var c = above ? At(l[k - 1] + d, SideTop + SideRows + r) : At(l[k] + d, SideTop + r);
                float m = depth < 2 ? 0.66f : depth < 4 ? 0.82f : 1f;      // the lip's shadow
                return new Color32((byte)(c.r * m), (byte)(c.g * m), (byte)(c.b * m), 255);
            }
            Color32 At(int x, int row) => px[(H - 1 - row) * W + (x & (W - 1))];
        }

        /// <summary>Tint for the hanging underside rocks (drawn grey for every Island): the hue of the Island's own cliff.</summary>
        public static Color Underside(string biome, Color tint)
        {
            var px = CoastCurves.ReadPng(CliffPath(biome), out _, out _);
            if (px == null) return tint;
            float r = 0f, g = 0f, b = 0f;
            foreach (var c in px) if (c.a > 0) { r += c.r / 53f; g += c.g / 57f; b += c.b / 73f; }      // 53 57 73: mean colour of island_underside_rock_3q
            float top = Mathf.Max(r, Mathf.Max(g, b));
            return new Color(r / top, g / top, b / top, 1f);
        }

        /// <summary>Cells the hanging rocks move up: a cliff picture ends higher than the old 96 px wall strips.</summary>
        public static float HangUp(string biome) => File.Exists(CliffPath(biome)) ? 0.9f : 0f;
    }
}
