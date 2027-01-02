using System.Collections.Generic;
using System.IO;
using IdleGrounds.Game;
using IdleGrounds.Game.Data;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

namespace IdleGrounds.Editor
{
    /// <summary>
    /// Builds the static world of floating Islands (ADR 0003) in the active scene: World/Grid/Island_&lt;key&gt;
    /// each with the ground Rule-Tile tilemap, the cliff-rim row under its bottom edge, underside rock
    /// decorations + base mist, zone markers, the veil (fog) and a small label. Positions: an existing
    /// Island_&lt;key&gt; keeps the position it has in the scene (the scene is the authority — designers move
    /// Islands in the Scene view); new ones start at the config default offsets (WORLD.islands col/row).
    /// Idempotent: the "World" object is replaced. Placeholder art comes from <see cref="IslandArtBuilder"/>.
    /// </summary>
    public static class WorldBuilder
    {
        const string TileDir = "Assets/_Project/Art/Tiles";
        const string DatabasePath = "Assets/_Project/Data/GameDatabase.asset";
        public const string SkyLayer = "Sky";
        const int TileTexSize = 32;

        struct IslandSpec
        {
            public string key, label;
            public string ground;
            public string tint;           // underside rock tint
            public bool unlocked;
            public (string zone, string role)[] zones;
        }

        /// <summary>A zone's rectangle from game-data.json (the one source of the layout).</summary>
        static CellRect ZoneRectOf(string zone)
        {
            var z = Data.ZoneRects(zone)[0];
            return new CellRect(z.r0, z.c0, z.r1, z.c1);
        }

        /// <summary>Scene position of an Island from WORLD.islands in game-data.json (cells; rows grow south).</summary>
        public static Vector3 PositionOf(string key)
        {
            var r = Data.Region(key);
            return new Vector3(r.islandCol, -r.islandRow, 0f);
        }

        static Sim.GameConfig Data => data ??= Sim.GameConfigJson.Load(File.ReadAllText(DataImporter.JsonPath)).Build();
        static Sim.GameConfig data;     // reloaded with every script reload

        struct CoastKeep
        {
            public BoundsInt bounds;
            public TileBase[] tiles;
            public int seed;
        }

        /// <summary>Underside rock tint of an Island (see <see cref="IslandCoastBuilder"/>).</summary>
        public static Color UndersideTint(string key)
        {
            foreach (var s in Specs)
                if (s.key == key) { ColorUtility.TryParseHtmlString(s.tint, out var c); return c; }
            return new Color(0.54f, 0.48f, 0.4f);
        }

        static readonly IslandSpec[] Specs =
        {
            new IslandSpec { key = "farm", label = "Farm", ground = "#3a3318", tint = "#8a7550", zones = new[] {
                ("centre", "noBuild/spawner"), ("midLeft", "noBuild"), ("sandField", "generator:sand") } },
            new IslandSpec { key = "center", label = "Center", ground = "#25351f", tint = "#8a7a66", unlocked = true, zones = new[] {
                ("cornerTL", "noBuild"), ("cornerTR", "noBuild/enemy:Fox Spirit"), ("cornerBL", "noBuild/fixture:quarry"),
                ("cornerBR", "noBuild"), ("midTop", "noBuild/fixture:spirittree"), ("centre", "spawner:bush"),
                ("clayField", "generator:clay"), ("quarryField", "generator:stone"), ("woodField", "generator:wood") } },
            new IslandSpec { key = "mine", label = "Mine", ground = "#2c2c33", tint = "#6d6d78", zones = new[] {
                ("centre", "noBuild/spawner") } },
            new IslandSpec { key = "grove", label = "Spirit Grove", ground = "#1e3a2b", tint = "#5f6650", zones = new[] {
                ("centre", "noBuild/spawner") } },
            new IslandSpec { key = "fishing", label = "Fishing", ground = "#16323b", tint = "#5d7480", zones = new[] {
                ("centre", "noBuild/spawner"), ("cornerTL", "fixture:spring"), ("springField", "generator:water") } },
            new IslandSpec { key = "volcano", label = "Volcano", ground = "#3a1c17", tint = "#4a3438", zones = new[] {
                ("centre", "noBuild/spawner") } },
            new IslandSpec { key = "celestial", label = "Celestial Peak", ground = "#231d40", tint = "#c9c4e6", zones = new[] {
                ("centre", "noBuild/spawner") } },
            // ADR 0007 Phase 4 (ground = the AT1 auto-tile sheets, IslandDressingBuilder)
            new IslandSpec { key = "lotus", label = "Lotus Marsh", ground = "#4f7a3a", tint = "#465c46", zones = new[] {
                ("centre", "noBuild/spawner") } },
            new IslandSpec { key = "thunder", label = "Thunder Crag", ground = "#4a5468", tint = "#42485c", zones = new[] {
                ("centre", "noBuild/spawner") } },
            new IslandSpec { key = "ravine", label = "Azure Beast Ravine", ground = "#557a3a", tint = "#6a5a44", zones = new[] {
                ("centre", "noBuild/spawner/enemy:Azure Wolf") } },
            new IslandSpec { key = "tribulation", label = "Tribulation Peak", ground = "#a9b8a8", tint = "#547462", zones = new[] {
                ("centre", "noBuild/spawner") } },
        };

        /// <summary>The keys of the Islands this builder knows (World specs).</summary>
        public static IEnumerable<string> SpecKeys() { foreach (var s in Specs) yield return s.key; }

        /// <summary>
        /// ADR 0007 Phase 4: builds only the Islands that are not in the scene yet (at their WORLD.islands position), under the
        /// existing World/Grid; the built Islands (their painted coasts, dressing, prefabs) are not touched. Returns the new keys.
        /// </summary>
        public static List<string> BuildMissing()
        {
            var made = new List<string>();
            using var edit = IslandPrefabs.Edit();
            EnsureTiles();
            IslandArtBuilder.EnsureArt();
            var have = new HashSet<string>();
            Island any = null;
            foreach (var isl in Object.FindObjectsByType<Island>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (!string.IsNullOrEmpty(isl.islandKey) && isl.name == "Island_" + isl.islandKey) { have.Add(isl.islandKey); any = isl; }
            if (any == null) { Debug.LogError("[IdleGrounds] BuildMissing: no Islands in the scene - run Build Islands."); return made; }
            var parent = any.transform.parent;
            foreach (var s in Specs)
            {
                if (have.Contains(s.key)) continue;
                BuildIsland(s, parent, PositionOf(s.key), null);
                made.Add(s.key);
            }
            CoreLoopBuilder.ApplyWorldSortingLayers();
            EditorUtility.SetDirty(parent.gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[IdleGrounds] Missing Islands built: " + string.Join(", ", made));
            return made;
        }

        [MenuItem("Idle Grounds/World/Build Islands")]
        public static void BuildIslands()
        {
            using var edit = IslandPrefabs.Edit();      // the Islands live in prefabs (scene size); saved back on exit
            EnsureTiles();
            EnsureSkySortingLayer();
            IslandArtBuilder.EnsureArt();

            // the scene is the authority: remember where existing Islands float before rebuilding
            var keep = new Dictionary<string, Vector3>();
            foreach (var isl in Object.FindObjectsByType<Island>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (!string.IsNullOrEmpty(isl.islandKey) && isl.name == "Island_" + isl.islandKey)     // not legacy Region_* grid objects
                    keep[isl.islandKey] = isl.transform.position;

            // the painted Coast is authored scene data: capture it so the rebuild restores it untouched
            var keepCoasts = new Dictionary<string, CoastKeep>();
            foreach (var isl in Object.FindObjectsByType<Island>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (string.IsNullOrEmpty(isl.islandKey) || isl.name != "Island_" + isl.islandKey || isl.coast == null) continue;
                isl.coast.CompressBounds();
                var b = isl.coast.cellBounds;
                keepCoasts[isl.islandKey] = new CoastKeep { bounds = b, tiles = b.size.x > 0 && b.size.y > 0 ? isl.coast.GetTilesBlock(b) : null, seed = isl.coastSeed };
            }

            var existing = GameObject.Find("World");
            if (existing != null) Object.DestroyImmediate(existing);


            var world = new GameObject("World");
            var grid = new GameObject("Grid");
            grid.transform.SetParent(world.transform, false);
            var g = grid.AddComponent<Grid>();
            g.cellSize = Vector3.one;

            foreach (var s in Specs)
            {
                Vector3 pos = keep.TryGetValue(s.key, out var kp) ? kp : PositionOf(s.key);
                BuildIsland(s, grid.transform, pos, keepCoasts.TryGetValue(s.key, out var kc) ? kc : (CoastKeep?)null);
            }
            CoreLoopBuilder.EnsureSortingLayers();
            CoreLoopBuilder.ApplyWorldSortingLayers();
            // paint a coast only where none exists, then derive rim / underside / veil / boundary from it
            IslandCoastBuilder.GenerateMissing();

            EditorUtility.SetDirty(world);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[IdleGrounds] World built: " + Specs.Length + " Islands.");
        }

        /// <summary>The "Sky" sorting layer, inserted at the very back (before Default): sky, clouds, undersides.</summary>
        public static void EnsureSkySortingLayer()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("m_SortingLayers");
            for (int i = 0; i < layers.arraySize; i++)
                if (layers.GetArrayElementAtIndex(i).FindPropertyRelative("name").stringValue == SkyLayer) return;
            layers.InsertArrayElementAtIndex(0);
            var e = layers.GetArrayElementAtIndex(0);
            e.FindPropertyRelative("name").stringValue = SkyLayer;
            e.FindPropertyRelative("uniqueID").uintValue = (uint)(Animator.StringToHash("SortingLayer_" + SkyLayer) & 0x7FFFFFFF);
            var locked = e.FindPropertyRelative("locked");
            if (locked != null && locked.propertyType == SerializedPropertyType.Boolean) locked.boolValue = false;
            else if (locked != null) locked.intValue = 0;
            tagManager.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
        }

        static float H01(string key, int i)
        {
            unchecked
            {
                int h = 17;
                foreach (char ch in key) h = h * 31 + ch;
                h = h * 7919 + i * 104729;
                return (Mathf.Abs(h) % 1000) / 1000f;
            }
        }

        internal static SpriteRenderer Deco(Transform parent, string name, Sprite s, Vector3 local, float scale, Color tint, int order, string layer)
        {
            var sr = new GameObject(name).AddComponent<SpriteRenderer>();
            sr.transform.SetParent(parent, false);
            sr.transform.localPosition = local;
            sr.transform.localScale = new Vector3(scale, scale, 1f);
            sr.sprite = s;
            sr.color = tint;
            sr.sortingLayerName = layer;
            sr.sortingOrder = order;
            return sr;
        }

        static void BuildIsland(IslandSpec s, Transform parent, Vector3 position, CoastKeep? keepCoast)
        {
            int n = Island.Cells;
            var go = new GameObject("Island_" + s.key);
            go.transform.SetParent(parent, false);
            go.transform.position = position;

            var island = go.AddComponent<Island>();
            island.islandKey = s.key;
            island.unlocked = s.unlocked;

            // Coast: the visual-only landmass (square + irregular margin, 47-blob Rule Tile), drawn UNDER the
            // playable ground. Painted by IslandCoastBuilder; kept as authored scene data on rebuilds.
            var coast = IslandCoastBuilder.EnsureCoastTilemap(island);

            // Ground tilemap: the playable square, centre-fill Rule Tile only (the coast blob draws the edges).
            var tmGo = new GameObject("Ground");
            tmGo.transform.SetParent(go.transform, false);
            var tilemap = tmGo.AddComponent<Tilemap>();
            var tr = tmGo.AddComponent<TilemapRenderer>();
            tr.sortingOrder = GroundOrder.Ground;
            FillGround(tilemap, s.key);
            island.tilemap = tilemap;

            if (keepCoast != null)
            {
                island.coastSeed = keepCoast.Value.seed;
                if (keepCoast.Value.tiles != null) coast.SetTilesBlock(keepCoast.Value.bounds, keepCoast.Value.tiles);
            }

            // Cliff rim + Underside (+ mist) are DERIVED from the Coast outline by IslandCoastBuilder.RebuildDerived.
            var cliffGo = new GameObject("CliffRim");
            cliffGo.transform.SetParent(go.transform, false);
            cliffGo.AddComponent<Tilemap>();
            cliffGo.AddComponent<TilemapRenderer>().sortingOrder = -1;
            new GameObject("Underside").transform.SetParent(go.transform, false);

            // Zones.
            var zonesGo = new GameObject("Zones");
            zonesGo.transform.SetParent(go.transform, false);
            foreach (var (zone, role) in s.zones)
            {
                var zGo = new GameObject(zone);
                zGo.transform.SetParent(zonesGo.transform, false);
                var zm = zGo.AddComponent<ZoneMarker>();
                zm.zoneName = zone;
                zm.role = role;
                zm.color = ZoneColor(role);
                zm.rects.Add(ZoneRectOf(zone));
            }

            // Veil (enabled while locked): fog masked to the whole landmass; sized/masked by IslandCoastBuilder.RebuildDerived.
            var veil = new GameObject("Veil");
            veil.transform.SetParent(go.transform, false);
            veil.AddComponent<SpriteRenderer>();
            veil.SetActive(!s.unlocked);
            island.veil = veil;

            // Label: small and subtle, just above the Island's top edge.
            var label = new GameObject("Label");
            label.transform.SetParent(go.transform, false);
            label.transform.localPosition = new Vector3(n * 0.5f, 1.1f, 0f);
            var t = label.AddComponent<TextMeshPro>();
            t.text = s.label;
            t.fontSize = 14f;
            t.alignment = TextAlignmentOptions.Center;
            t.color = new Color(0.9f, 0.93f, 0.95f, 0.6f);
            t.fontStyle = FontStyles.Bold;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.rectTransform.sizeDelta = new Vector2(30f, 2f);
            t.GetComponent<MeshRenderer>().sortingOrder = 101;
            t.ForceMeshUpdate();
        }

        /// <summary>Fills the playable square (and nothing else) with the Island's ground tile.</summary>
        static void FillGround(Tilemap tilemap, string key)
        {
            int n = Island.Cells;
            TileBase tile = AssetDatabase.LoadAssetAtPath<TileBase>(IslandArtBuilder.GroundTilePath(key));
            if (tile == null) tile = AssetDatabase.LoadAssetAtPath<Tile>($"{TileDir}/Ground_{key}.asset");
            var tiles = new TileBase[n * n];
            for (int i = 0; i < tiles.Length; i++) tiles[i] = tile;
            tilemap.ClearAllTiles();
            // Cell (col,row) -> tilemap cell (col, -row-1).
            tilemap.SetTilesBlock(new BoundsInt(0, -n, 0, n, n, 1), tiles);
            tilemap.CompressBounds();
        }

        /// <summary>
        /// Brings every Island in the scene to the size and layout of game-data.json (ADR 0008): playable ground, zone markers,
        /// label, the coast re-cut from its own seed (same silhouette, hand edits are lost), all that hangs off it, zone
        /// overlays, world positions. Run it after GRID.cells, ZONES or WORLD.islands change.
        /// </summary>
        [MenuItem("Idle Grounds/World/Rebuild All Islands For The Grid Size (overwrites coasts)")]
        public static void RebuildForGridSize()
        {
            var db = AssetDatabase.LoadAssetAtPath<GameDatabase>(DatabasePath);
            using (IslandPrefabs.Edit())
            {
                foreach (var isl in Object.FindObjectsByType<Island>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (string.IsNullOrEmpty(isl.islandKey) || isl.name != "Island_" + isl.islandKey) continue;
                    FillGround(isl.tilemap, isl.islandKey);
                    foreach (var zm in isl.GetComponentsInChildren<ZoneMarker>(true)) { zm.rects.Clear(); zm.rects.Add(ZoneRectOf(zm.zoneName)); }
                    var label = isl.transform.Find("Label");
                    if (label != null) label.localPosition = new Vector3(Island.Cells * 0.5f, 1.1f, 0f);
                    IslandCoastBuilder.PaintCoast(isl, isl.coastSeed);
                    IslandCoastBuilder.RebuildDerived(isl);
                }
                BuildZoneOverlays(db);
                CoreLoopBuilder.ApplyWorldSortingLayers();
                IslandCoastBuilder.PlaceIslands();
            }
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[IdleGrounds] Islands rebuilt at " + Island.Cells + " x " + Island.Cells + " cells.");
        }

        // ---- in-game zone overlays (ui.js drawRegionGround U:767) ----

        static Color Rgba(int r, int g, int b, float a) => new Color(r / 255f, g / 255f, b / 255f, a);
        static readonly Color ZoneFill = Rgba(74, 222, 128, 0.05f), ZoneEdge = Rgba(74, 222, 128, 0.18f);
        static readonly Color EnemyFill = Rgba(248, 113, 113, 0.07f), EnemyEdge = Rgba(248, 113, 113, 0.30f);
        static readonly Color FrameColour = Rgba(74, 222, 128, 0.30f);
        /// <summary>FIELD_TINT (ui.js:54): generator-field [fill, edge] per produced item; unknown = sand.</summary>
        static readonly Dictionary<string, (Color fill, Color edge)> FieldTint = new Dictionary<string, (Color, Color)>
        {
            { "clay", (Rgba(184, 115, 66, 0.30f), Rgba(220, 190, 120, 0.4f)) },
            { "sand", (Rgba(226, 201, 126, 0.28f), Rgba(220, 190, 120, 0.4f)) },
            { "stone", (Rgba(148, 163, 184, 0.22f), Rgba(148, 163, 184, 0.4f)) },
            { "water", (Rgba(96, 165, 250, 0.28f), Rgba(96, 165, 250, 0.45f)) },
        };
        public const string OverlayName = "ZoneOverlay";
        const string OverlayLayer = "Ground";
        const int FillOrder = 10, EdgeOrder = 11, FrameOrder = 12;

        /// <summary>
        /// Builds each Island's "ZoneOverlay" child from the GameDatabase config: no-build zones (green 5% +
        /// dashed 18% edge), generator fields (FIELD_TINT by item), the enemy zone (red 7% / 30%), all 1 px
        /// dashed edges, and the 2 px region frame rgba(74,222,128,.30) — SpriteRenderers on the Ground
        /// sorting layer above the tilemap (under link lines / reach circles). Also puts the 64 px 🔒 at the
        /// centre of every veil. The rects sit under a "Tints" child that <see cref="PlacementGuide"/> shows only while
        /// placing / demolishing (ADR 0005: at rest the painted dressing shows the zones). Idempotent (old overlay / lock replaced).
        /// </summary>
        public static void BuildZoneOverlays(GameDatabase db) => BuildZoneOverlays(db, null);

        /// <summary><see cref="BuildZoneOverlays(GameDatabase)"/> for the Islands in <paramref name="only"/> (null = all).</summary>
        public static void BuildZoneOverlays(GameDatabase db, ICollection<string> only)
        {
            if (db == null) { Debug.LogError("[IdleGrounds] BuildZoneOverlays: no GameDatabase."); return; }
            using var edit = IslandPrefabs.Edit();
            BuildingsBuilder.EnsureShapes();
            var square = BuildingsBuilder.square;
            var cfg = db.BuildConfig();
            int n = 0;
            foreach (var region in Object.FindObjectsByType<Island>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (only != null && !only.Contains(region.islandKey)) continue;
                var old = region.transform.Find(OverlayName);
                if (old != null) Object.DestroyImmediate(old.gameObject);
                var def = cfg.Region(region.islandKey);
                if (def == null) continue;
                var root = new GameObject(OverlayName).transform;
                root.SetParent(region.transform, false);
                // ADR 0005: the resting look is the painted dressing (IslandDressingBuilder); the flat tints + dashed
                // edges only show while placing / demolishing (PlacementGuide), when build limits matter
                var tints = new GameObject("Tints").transform;
                tints.SetParent(root, false);

                foreach (var z in def.noBuild)
                    foreach (var r in cfg.ZoneRects(z)) AddZoneRect(tints, "NoBuild_" + z, r, ZoneFill, ZoneEdge, square);
                foreach (var gen in def.generators)
                {
                    var tint = gen.item != null && FieldTint.TryGetValue(gen.item, out var t) ? t : FieldTint["sand"];
                    foreach (var r in cfg.ZoneRects(gen.zone)) AddZoneRect(tints, "Field_" + gen.item + "_" + gen.zone, r, tint.fill, tint.edge, square);
                }
                var ez = def.enemies;
                if (ez != null && ez.enabled && !string.IsNullOrEmpty(ez.zone))
                    foreach (var r in cfg.ZoneRects(ez.zone)) AddZoneRect(tints, "Enemy_" + ez.zone, r, EnemyFill, EnemyEdge, square);

                tints.gameObject.SetActive(false);
                root.gameObject.AddComponent<PlacementGuide>().guide = tints.gameObject;

                if (region.veil != null) BuildVeilLock(region.veil.transform);
                EditorUtility.SetDirty(region.gameObject);
                n++;
            }
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[IdleGrounds] Zone overlays built for " + n + " Islands.");
        }

        static void AddZoneRect(Transform root, string name, IdleGrounds.Sim.ZoneRect r, Color fill, Color edge, Sprite square)
        {
            float w = r.c1 - r.c0 + 1, h = r.r1 - r.r0 + 1;
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(r.c0, -r.r0, 0f);       // top-left of the rect
            var fillSr = new GameObject("Fill").AddComponent<SpriteRenderer>();
            fillSr.transform.SetParent(go.transform, false);
            fillSr.sprite = square;
            fillSr.color = fill;
            fillSr.sortingLayerName = OverlayLayer;
            fillSr.sortingOrder = FillOrder;
            fillSr.transform.localPosition = new Vector3(w * 0.5f, -h * 0.5f, 0f);
            fillSr.transform.localScale = new Vector3(w, h, 1f);
            var e = BuildingsBuilder.Frame(go.transform, "Edge", EdgeOrder, OverlayLayer);
            e.transform.localPosition = Vector3.zero;
            e.Set(w, h, ViewKit.U(1f), edge, true);                         // setLineDash([4, 4]), 1 px
        }

        /// <summary>drawRegionVeil: 64 px 🔒 at the region centre (child of the veil).</summary>
        static void BuildVeilLock(Transform veil)
        {
            var old = veil.Find("Lock");
            if (old != null) Object.DestroyImmediate(old.gameObject);
            var s = CoreLoopBuilder.Emoji("ui_lock");
            if (s == null) return;
            var sr = new GameObject("Lock").AddComponent<SpriteRenderer>();
            sr.transform.SetParent(veil, false);
            sr.sprite = s;
            sr.sortingLayerName = "Overlay";
            sr.sortingOrder = 2;
            float m = Mathf.Max(s.bounds.size.x, s.bounds.size.y);
            float k = ViewKit.U(64f) / Mathf.Max(0.0001f, m);
            var vs = veil.localScale;
            // the veil spans the whole irregular landmass: keep the lock at the play area's centre
            var isl = veil.parent;
            sr.transform.position = isl != null ? isl.TransformPoint(new Vector3(Island.Cells * 0.5f, -Island.Cells * 0.5f, 0f)) : veil.position;
            sr.transform.localScale = new Vector3(k / Mathf.Max(0.0001f, vs.x), k / Mathf.Max(0.0001f, vs.y), 1f);
        }

        static Color ZoneColor(string role)
        {
            if (role.Contains("generator:clay")) return new Color(0.72f, 0.45f, 0.26f);
            if (role.Contains("generator:sand")) return new Color(0.89f, 0.79f, 0.49f);
            if (role.Contains("generator:stone")) return new Color(0.58f, 0.64f, 0.72f);
            if (role.Contains("generator:water")) return new Color(0.38f, 0.65f, 0.98f);
            if (role.Contains("generator:wood")) return new Color(0.76f, 0.59f, 0.35f);
            if (role.Contains("enemy")) return new Color(0.97f, 0.44f, 0.44f);
            if (role.Contains("fixture")) return new Color(0.98f, 0.75f, 0.14f);
            if (role.StartsWith("noBuild")) return new Color(0.29f, 0.87f, 0.50f);
            return new Color(0.6f, 0.9f, 0.9f);
        }

        // ---- tile assets ----

        public static void EnsureTiles()
        {
            Directory.CreateDirectory(TileDir);
            WritePng(TileDir + "/white.png", Color.white, 1, 1, 1, false);
            foreach (var s in Specs)
            {
                ColorUtility.TryParseHtmlString(s.ground, out var c);
                string png = $"{TileDir}/Ground_{s.key}.png";
                WritePng(png, c, TileTexSize, TileTexSize, TileTexSize, true);
                string assetPath = $"{TileDir}/Ground_{s.key}.asset";
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(png);
                var tile = AssetDatabase.LoadAssetAtPath<Tile>(assetPath);
                if (tile == null)
                {
                    tile = ScriptableObject.CreateInstance<Tile>();
                    AssetDatabase.CreateAsset(tile, assetPath);
                }
                tile.sprite = sprite;
                tile.colliderType = Tile.ColliderType.None;
                EditorUtility.SetDirty(tile);
            }
            AssetDatabase.SaveAssets();
        }

        static void WritePng(string path, Color c, int w, int h, int ppu, bool gridLine)
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var line = Color.Lerp(c, Color.white, 0.05f); // faint cell grid like the original (white @ 5%)
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = (gridLine && (x == 0 || y == 0)) ? line : c;
            tex.SetPixels(px);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Sprite;
            imp.spriteImportMode = SpriteImportMode.Single;
            imp.spritePixelsPerUnit = ppu;
            imp.filterMode = FilterMode.Point;
            imp.textureCompression = TextureImporterCompression.Uncompressed;
            imp.mipmapEnabled = false;
            imp.alphaIsTransparency = true;
            imp.SaveAndReimport();
        }
    }
}
