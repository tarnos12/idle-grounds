using System.IO;
using IdleGrounds.Game;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static IdleGrounds.Editor.BuildingsBuilder;
using static IdleGrounds.Editor.CoreLoopBuilder;
using static IdleGrounds.Editor.ProgressionBuilder;

namespace IdleGrounds.Editor
{
    /// <summary>
    /// ADR 0003 view side, reproducible: the Sky root (3/4 top-down: depth vignette + a CloudSea of cloud puffs at 3 depths, all
    /// on the "Sky" sorting layer), camera clear colour = sky base (the abyss), the QiTrail
    /// world prefab + <see cref="QiTrailSync"/> (Runtime/QiTrails), <see cref="SkyWispViewSync"/>
    /// (Runtime/SkyWisps, reusing the Wisp prefab), the BridgePanel UI prefab under UI/Canvas wired into
    /// BuildController, the ShrinePanel (ADR 0007) and <see cref="SkyPathSync"/> (Runtime/SkyPaths). The Islands themselves: <see cref="WorldBuilder"/>.
    /// </summary>
    public static class IslandsBuilder
    {
        const string ScenePath = "Assets/_Project/Scenes/Game.unity";
        const string Sky = WorldBuilder.SkyLayer;

        [MenuItem("Idle Grounds/Prefabs/Build Island + Bridge Prefabs (ADR 0003)")]
        public static void BuildAllPrefabs()
        {
            EnsureSortingLayers();
            WorldBuilder.EnsureSkySortingLayer();
            EnsureShapes();
            IslandArtBuilder.EnsureArt();
            Directory.CreateDirectory(WorldPrefabDir);
            Directory.CreateDirectory(UiPrefabDir);
            BuildQiTrailPrefab();
            BuildBridgePanelPrefab();
            BuildShrinePanelPrefab();
            BuildRequestPanelPrefab();
            AssetDatabase.SaveAssets();
            Debug.Log("[IdleGrounds] Island + bridge prefabs built.");
        }

        /// <summary>The bridge panel prefab only. Used by <see cref="UiRebuild"/>.</summary>
        internal static void BuildUiPrefabsOnly()
        {
            EnsureShapes();
            Directory.CreateDirectory(UiPrefabDir);
            BuildBridgePanelPrefab();
            BuildShrinePanelPrefab();
            BuildRequestPanelPrefab();
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Idle Grounds/Scene/Install Islands, Sky + Bridges (ADR 0003)")]
        public static void InstallMenu()
        {
            var scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath) scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            BuildAllPrefabs();
            InstallIntoActiveScene();
            EditorSceneManager.SaveScene(scene);
            Debug.Log("[IdleGrounds] Islands, sky + bridges installed into " + ScenePath);
        }

        // ------------------------------------------------------------------ prefabs

        static void BuildQiTrailPrefab()
        {
            var root = new GameObject("QiTrail");
            var v = root.AddComponent<QiTrailView>();
            var frames = IslandArtBuilder.Frames(IslandArtBuilder.QiTrail);
            // under buildings, above every tilemap (Ground layer like the link threads)
            var line = Sr(root.transform, "Line", 45, frames.Length > 0 ? frames[0] : null, "Ground");
            line.drawMode = SpriteDrawMode.Tiled;
            line.tileMode = SpriteTileMode.Continuous;
            Set(v, "line", line);
            SetArray(v, "frames", frames);
            Save(root, WorldPrefabDir + "/QiTrail.prefab");
        }

        static void BuildBridgePanelPrefab()
        {
            var root = Stretch(NewUi("BridgePanel", null));
            var view = root.gameObject.AddComponent<BridgePanelView>();
            var panel = Chip(root, "Panel", new Color(UiPalette.Bg2.r, UiPalette.Bg2.g, UiPalette.Bg2.b, 0.97f), UiPalette.Line, raycast: true);
            UiSkin.Attach(panel.gameObject, "ui_panel_jade");
            panel.gameObject.AddComponent<UiDock>();
            var prt = panel.rectTransform;
            prt.anchorMin = new Vector2(0f, 0f); prt.anchorMax = new Vector2(1f, 0f);
            prt.pivot = new Vector2(0.5f, 0f);
            prt.sizeDelta = new Vector2(-24f, 100f);
            prt.anchoredPosition = new Vector2(0f, 68f);
            ColW(panel.gameObject, 14, 8);
            Fit(panel.gameObject, false, true);

            // two lines: title bar (icon, title, Unpair, Close) over the state line (pairing status | buffer)
            var head = NewUi("Header", prt);
            Row(head.gameObject, 0, 0, 10);
            var icon = Icon(head, "Icon", Emoji("bld_wisp_lantern"), 33);
            var title = Label(head, "Title", "Spirit Bridge", 21f, UiPalette.Text, true);
            Le(NewUi("Spacer", head), flexW: 1);
            var unpair = SmallButton(head, "Unpair", "Unpair", UiPalette.Danger, 120, 36);
            var close = SmallButton(head, "Close", "x", UiPalette.Text, 42, 36);
            var stateRow = NewUi("StateRow", prt);
            Row(stateRow.gameObject, 0, 0, 24);
            var status = Label(stateRow, "Status", "Unpaired", 19f, UiPalette.MutedSoft, true);
            var buffer = Label(stateRow, "Buffer", "Buffer 0/20", 19f, UiPalette.Text, true);

            var hint = Wrap(Label(prt, "Hint", "", 18f, UiPalette.Muted, false));
            var empty = Wrap(Label(prt, "Empty", "", 18f, UiPalette.Amber, false));

            var rows = NewUi("Candidates", prt);
            ColW(rows.gameObject, 0, 6);
            Fit(rows.gameObject, false, true);

            // candidate row template: [island icon] "Mine bridge - 128 cells"  [Send to]  [Receive from]
            var rowImg = Chip(rows, "RowTemplate", UiPalette.Panel, UiPalette.Line, raycast: true);
            Row(rowImg.gameObject, 10, 4, 10);
            Le(rowImg, -1, 44);
            var br = rowImg.gameObject.AddComponent<BridgeRow>();
            br.icon = Icon(rowImg.rectTransform, "Icon", Emoji("ui_area_mine"), 26);
            br.label = Label(rowImg.rectTransform, "Label", "Mine bridge - 128 cells", 18f, UiPalette.Text, true);
            Le(NewUi("Spacer", rowImg.rectTransform), flexW: 1);
            br.sendButton = SmallButton(rowImg.rectTransform, "Send", "Send to >", UiPalette.Hex("#67e8f9"), 160, 34);
            br.receiveButton = SmallButton(rowImg.rectTransform, "Receive", "< Receive from", UiPalette.Hex("#bef264"), 200, 34);
            EditorUtility.SetDirty(br);

            var reason = Label(prt, "Reason", "", 18f, UiPalette.Danger, true);

            Set(view, "panel", panel.gameObject);
            Set(view, "icon", icon);
            Set(view, "titleText", title);
            Set(view, "statusText", status);
            Set(view, "bufferText", buffer);
            Set(view, "hintText", hint);
            Set(view, "rowsRoot", rows);
            Set(view, "rowTemplate", br);
            Set(view, "emptyText", empty);
            Set(view, "unpairButton", unpair);
            Set(view, "reasonText", reason);
            Set(view, "closeButton", close);
            rowImg.gameObject.SetActive(false);
            empty.gameObject.SetActive(false);
            panel.gameObject.SetActive(false);
            Save(root.gameObject, UiPrefabDir + "/BridgePanel.prefab");
        }

        /// <summary>Sky-Bridge Shrine panel (ADR 0007): header (icon, title, close), hint, one row per Island in Tribute order.</summary>
        static void BuildShrinePanelPrefab()
        {
            var root = Stretch(NewUi("ShrinePanel", null));
            var view = root.gameObject.AddComponent<ShrinePanelView>();
            var panel = Chip(root, "Panel", new Color(UiPalette.Bg2.r, UiPalette.Bg2.g, UiPalette.Bg2.b, 0.97f), UiPalette.Line, raycast: true);
            UiSkin.Attach(panel.gameObject, "ui_panel_jade");
            panel.gameObject.AddComponent<UiDock>();
            var prt = panel.rectTransform;
            prt.anchorMin = new Vector2(0f, 0f); prt.anchorMax = new Vector2(1f, 0f);
            prt.pivot = new Vector2(0.5f, 0f);
            prt.sizeDelta = new Vector2(-24f, 100f);
            prt.anchoredPosition = new Vector2(0f, 68f);
            ColW(panel.gameObject, 14, 8);
            Fit(panel.gameObject, false, true);

            var head = NewUi("Header", prt);
            Row(head.gameObject, 0, 0, 10);
            var icon = Icon(head, "Icon", Emoji("ui_shrine"), 33);
            var title = Label(head, "Title", "Sky-Bridge Shrine", 21f, UiPalette.Text, true);
            Le(NewUi("Spacer", head), flexW: 1);
            var close = SmallButton(head, "Close", "x", UiPalette.Text, 42, 36);
            var hint = Wrap(Label(prt, "Hint", "", 18f, UiPalette.Muted, false));

            var rows = NewUi("Islands", prt);
            ColW(rows.gameObject, 0, 4);
            Fit(rows.gameObject, false, true);
            // row template: [island icon] "2. Fishing  [item] 3/15  [item] 0/10 ..."
            var rowImg = Chip(rows, "RowTemplate", UiPalette.Panel, UiPalette.Line, raycast: false);
            Row(rowImg.gameObject, 10, 3, 10);
            Le(rowImg, -1, 38);
            var sr = rowImg.gameObject.AddComponent<ShrineRow>();
            sr.background = rowImg;
            sr.icon = Icon(rowImg.rectTransform, "Icon", Emoji("ui_area_mine"), 26);
            sr.label = Label(rowImg.rectTransform, "Label", "1. Mine", 18f, UiPalette.Text, true);
            Le(sr.label, flexW: 1);
            EditorUtility.SetDirty(sr);

            Set(view, "panel", panel.gameObject);
            Set(view, "icon", icon);
            Set(view, "titleText", title);
            Set(view, "hintText", hint);
            Set(view, "rowsRoot", rows);
            Set(view, "rowTemplate", sr);
            Set(view, "closeButton", close);
            rowImg.gameObject.SetActive(false);
            panel.gameObject.SetActive(false);
            Save(root.gameObject, UiPrefabDir + "/ShrinePanel.prefab");
        }

        /// <summary>Request panel (ADR 0007 §4): header (portrait, name + role, close), the NPC's line, hint, three request cards
        /// ([reward icon] name / have-need / reward / wait, Pick button).</summary>
        static void BuildRequestPanelPrefab()
        {
            var root = Stretch(NewUi("RequestPanel", null));
            var view = root.gameObject.AddComponent<RequestPanelView>();
            var panel = Chip(root, "Panel", new Color(UiPalette.Bg2.r, UiPalette.Bg2.g, UiPalette.Bg2.b, 0.97f), UiPalette.Line, raycast: true);
            UiSkin.Attach(panel.gameObject, "ui_panel_jade");
            panel.gameObject.AddComponent<UiDock>();
            var prt = panel.rectTransform;
            prt.anchorMin = new Vector2(0f, 0f); prt.anchorMax = new Vector2(1f, 0f);
            prt.pivot = new Vector2(0.5f, 0f);
            prt.sizeDelta = new Vector2(-24f, 100f);
            prt.anchoredPosition = new Vector2(0f, 68f);
            ColW(panel.gameObject, 14, 8);
            Fit(panel.gameObject, false, true);

            var head = NewUi("Header", prt);
            Row(head.gameObject, 0, 0, 10);
            var portrait = Icon(head, "Portrait", Emoji("ui_request"), 64);
            var title = Label(head, "Title", "Steward Lin", 21f, UiPalette.Text, true);
            Le(NewUi("Spacer", head), flexW: 1);
            var close = SmallButton(head, "Close", "x", UiPalette.Text, 42, 36);
            var line = Wrap(Label(prt, "Line", "", 18f, UiPalette.MutedSoft, false));
            line.fontStyle = FontStyles.Italic;
            var hint = Wrap(Label(prt, "Hint", "", 16f, UiPalette.Muted, false));

            var rows = NewUi("Requests", prt);
            ColW(rows.gameObject, 0, 6);
            Fit(rows.gameObject, false, true);
            // card template: [reward icon] "name / [item] 12/60 ... / reward / waits"  [Pick]
            var rowImg = Chip(rows, "RowTemplate", UiPalette.Panel, UiPalette.Line, raycast: false);
            Row(rowImg.gameObject, 10, 6, 10);
            rowImg.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleLeft;
            var rr = rowImg.gameObject.AddComponent<RequestRow>();
            rr.background = rowImg;
            rr.icon = Icon(rowImg.rectTransform, "Icon", Emoji("ui_request"), 44);
            rr.label = Wrap(Label(rowImg.rectTransform, "Label", "Bamboo Nursery", 18f, UiPalette.Text, false));
            Le(rr.label, flexW: 1);
            rr.pickButton = SmallButton(rowImg.rectTransform, "Pick", "Pick", UiPalette.Text, 96, 36);
            rr.pickLabel = rr.pickButton.GetComponentInChildren<TextMeshProUGUI>(true);
            EditorUtility.SetDirty(rr);

            Set(view, "panel", panel.gameObject);
            Set(view, "portrait", portrait);
            Set(view, "titleText", title);
            Set(view, "lineText", line);
            Set(view, "hintText", hint);
            Set(view, "rowsRoot", rows);
            Set(view, "rowTemplate", rr);
            Set(view, "closeButton", close);
            rowImg.gameObject.SetActive(false);
            panel.gameObject.SetActive(false);
            Save(root.gameObject, UiPrefabDir + "/RequestPanel.prefab");
        }

        // ------------------------------------------------------------------ scene

        static ParallaxLayer Layer(Transform parent, string name, Sprite s, int order, ParallaxLayer.Mode mode,
            float centre, float height, float scroll, float drift, Camera cam, Color tint)
        {
            var sr = Sr(parent, name, order, s, Sky);
            sr.color = tint;
            var p = sr.gameObject.AddComponent<ParallaxLayer>();
            p.mode = mode;
            p.bandCentre = centre;
            p.bandHeight = height;
            p.scroll = scroll;
            p.drift = drift;
            Set(p, "target", cam);
            return p;
        }

        // ------------------------------------------------------------------ sky: looking DOWN into a sea of clouds

        /// <summary>Camera clear colour: the deep blue-teal of the abyss under the Islands (screen edges).</summary>
        public static readonly Color AbyssEdge = IslandArtBuilder.SkyBase;
        /// <summary>Slightly lighter depth colour toward the screen centre (no horizon band).</summary>
        public static readonly Color AbyssCentre = new Color32(0x1b, 0x46, 0x58, 0xff);
        const string DepthPath = IslandArtBuilder.SkyDir + "/sky_depth_vignette_64x36.png";
        const string CloudPuffPath = "Assets/_Project/Art/Incoming/sky/sky_cloudpuff_3q_128x64_3f.png";
        const string IncSky = "Assets/_Project/Art/Incoming/sky/";
        const string IncIslands = "Assets/_Project/Art/Incoming/islands/";
        const string SeaBasePath = IncSky + "sky_sea_base_1024x1024.png", SeaWispsPath = IncSky + "sky_sea_wisps_1024x1024.png";
        /// <summary>sky_depth_512x512 as the deepest layer (heavily tinted toward the depth colour).</summary>
        public static bool UseSkyDepthTexture = false;

        /// <summary>A smooth elliptical vignette (lighter centre, abyss edges), stretched over the view by a Fill <see cref="ParallaxLayer"/>.</summary>
        static Sprite EnsureDepthSprite()
        {
            if (!File.Exists(DepthPath))
            {
                const int w = 64, h = 36;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                var px = new Color[w * h];
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        float dx = (x + 0.5f) / w * 2f - 1f, dy = (y + 0.5f) / h * 2f - 1f;
                        float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / 1.25f);
                        float k = d * d * (3f - 2f * d);
                        px[y * w + x] = Color.Lerp(AbyssCentre, AbyssEdge, k);
                    }
                tex.SetPixels(px);
                File.WriteAllBytes(DepthPath, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                AssetDatabase.ImportAsset(DepthPath, ImportAssetOptions.ForceSynchronousImport);
                var imp = (TextureImporter)AssetImporter.GetAtPath(DepthPath);
                imp.textureType = TextureImporterType.Sprite;
                imp.spriteImportMode = SpriteImportMode.Single;
                imp.spritePixelsPerUnit = 32;
                imp.filterMode = FilterMode.Bilinear;      // a smooth light falloff, not pixel art
                imp.textureCompression = TextureImporterCompression.Uncompressed;
                imp.mipmapEnabled = false;
                imp.wrapMode = TextureWrapMode.Clamp;
                imp.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(DepthPath);
        }

        /// <summary>
        /// Sky root for the 3/4 top-down view: no horizon, moon or mountains - the camera looks DOWN past the
        /// Islands into a calm abyss. A depth vignette (fill) plus a <see cref="CloudSea"/> of cloud puffs
        /// gathered in loose banks at three parallax depths (far = 1x, low contrast, tinted toward the abyss; mid/near = 2x),
        /// all on the Sky sorting layer BEHIND the Islands' drop shadows / undersides (orders 20+).
        /// </summary>
        [MenuItem("Idle Grounds/World/Rebuild Sky (cloud sea)")]
        public static void RebuildSkyMenu()
        {
            var camCtl = Object.FindFirstObjectByType<CameraController>();
            BuildSky(camCtl != null ? camCtl.GetComponent<Camera>() : Camera.main);
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log("[IdleGrounds] Sky (cloud sea) rebuilt.");
        }

        public static void BuildSky(Camera cam)
        {
            var old = GameObject.Find("Sky");
            if (old != null && old.transform.parent == null) Object.DestroyImmediate(old);
            var root = new GameObject("Sky").transform;
            Layer(root, "Depth", EnsureDepthSprite(), -100, ParallaxLayer.Mode.Fill, 0f, 1f, 0f, 0f, cam, Color.white);

            // ART-SPEC §3.6 top-down cloud sea: tiled layers at integer scale, each deeper one smaller, darker, slower
            Color Abyss(float toAbyss, float alpha) { var c = Color.Lerp(Color.white, AbyssCentre, toAbyss); c.a = alpha; return c; }
            if (UseSkyDepthTexture)
                TileLayer(root, "DepthTexture", IncSky + "sky_depth_512x512.png", -96, 0.04f, 2, new Vector2(0.02f, 0f), cam, Abyss(0.85f, 0.35f));
            // §3.11.6: one calm opaque sea + thin wisps drifting over it, no tint, instead of the three cloud layers and the loose puffs
            bool calmSea = File.Exists(SeaBasePath);
            if (calmSea)
            {
                TileLayer(root, "SeaBase", SeaBasePath, -90, 0.12f, 2, new Vector2(0.10f, 0.02f), cam, Color.white);
                TileLayer(root, "SeaWisps", SeaWispsPath, -74, 0.28f, 2, new Vector2(0.28f, 0.04f), cam, Color.white);
            }
            else
            {
            TileLayer(root, "CloudSeaFar", IncSky + "sky_cloudsea_far_512x512.png", -90, 0.10f, 1, new Vector2(0.10f, 0.02f), cam, Abyss(0.80f, 0.38f));
            TileLayer(root, "CloudSeaMid", IncSky + "sky_cloudsea_mid_512x512.png", -74, 0.22f, 2, new Vector2(0.22f, 0.03f), cam, Abyss(0.62f, 0.50f));
            TileLayer(root, "CloudSeaNear", IncSky + "sky_cloudsea_near_512x256.png", -58, 0.45f, 2, new Vector2(0.55f, 0.05f), cam, Abyss(0.35f, 0.35f));
            }

            var puffs = IslandArtBuilder.Frames(CloudPuffPath);
            // (sky_sunbeam light shafts were tried: on the dark abyss they read as grey smears, so they are left out)
            var fieldGo = new GameObject("CloudSea");
            fieldGo.transform.SetParent(root, false);
            var field = fieldGo.AddComponent<CloudSea>();
            Set(field, "target", cam);
            var list = new System.Collections.Generic.List<CloudSea.Puff>();
            var rng = new System.Random(0x5EA0C1D);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            Vector2 tile = field.tile;
            var placed = new System.Collections.Generic.List<(Vector2 p, float r)>();

            // mid-distance background islands (3/4 view): the distant set + five mini-islands (the first _3q underside
            // delivery, preserved in Art/Sky/BackgroundIslands because later underside redraws reuse those keys),
            // hazed toward the abyss, between the far and mid cloud layers; small and sparse
            var distant = new System.Collections.Generic.List<(Sprite s, float haze)>();
            foreach (var s in IslandArtBuilder.Frames(IncSky + "sky_island_distant_96x96_4f.png")) distant.Add((s, 0.30f));
            foreach (var f in new[] { "sky_bgisle_rock_3q_256x192.png", "sky_bgisle_roots_3q_192x160.png", "sky_bgisle_stalactite_3q_96x160.png",
                         "sky_bgisle_vines_3q_128x128.png", "sky_bgisle_lavadrip_3q_128x160_4f.png" })
            {
                var fr = IslandArtBuilder.Frames("Assets/_Project/Art/Sky/BackgroundIslands/" + f);
                if (fr.Length > 0) distant.Add((fr[0], 0.52f));
            }
            if (distant.Count > 0)
            {
                int n = Mathf.Min(9, distant.Count);
                for (int i = 0; i < n; i++)
                {
                    var (s, haze) = distant[i];             // each variant once: 4 distant islands + the 5 _3q mini-islands
                    Vector2 home = default;
                    float rad = Mathf.Max(s.bounds.size.x, s.bounds.size.y) * 0.5f + 14f;      // well spread out
                    for (int tries = 0; tries < 60; tries++)
                    {
                        home = new Vector2(R(-tile.x * 0.5f, tile.x * 0.5f), R(-tile.y * 0.5f, tile.y * 0.5f));
                        bool ok = true;
                        foreach (var q in placed) if ((q.p - home).sqrMagnitude < (q.r + rad) * (q.r + rad)) { ok = false; break; }
                        if (ok) break;
                    }
                    placed.Add((home, rad));
                    var sr = Sr(fieldGo.transform, "DistantIsland" + i, -72, s, Sky);
                    sr.color = Abyss(haze, 1f);
                    sr.flipX = rng.NextDouble() < 0.5;
                    list.Add(new CloudSea.Puff { t = sr.transform, home = home, parallax = 0.16f, drift = 0.04f });
                }
            }

            // loose top-down cloud puffs over the tiled layers (fewer than before: the cloud sea carries the depth now)
            // (name, count, scale, parallax, drift, tint toward the abyss, alpha, order)
            var layers = new (string name, int count, int scale, float parallax, float drift, float toAbyss, float alpha, int order)[]
            {
                ("Mid", 10, 1, 0.28f, 0.25f, 0.42f, 0.75f, -70),
                ("Near", 6, 2, 0.48f, 0.45f, 0.32f, 0.70f, -56),
            };
            if (puffs.Length > 0 && !calmSea)
                foreach (var L in layers)
                {
                    var tint = Abyss(L.toAbyss, L.alpha);
                    int banks = Mathf.Max(2, L.count / 4);
                    var centres = new Vector2[banks];
                    for (int b = 0; b < banks; b++) centres[b] = new Vector2(R(-tile.x * 0.5f, tile.x * 0.5f), R(-tile.y * 0.5f, tile.y * 0.5f));
                    float radius = 1.5f * L.scale;
                    placed.Clear();
                    for (int i = 0; i < L.count; i++)
                    {
                        Vector2 home = default;
                        var c = centres[i % banks];
                        for (int tries = 0; tries < 40; tries++)
                        {
                            home = c + new Vector2(R(-6f, 6f) * L.scale, R(-2.5f, 2.5f) * L.scale);
                            bool ok = true;
                            foreach (var q in placed) if ((q.p - home).sqrMagnitude < (q.r + radius) * (q.r + radius)) { ok = false; break; }
                            if (ok) break;
                        }
                        placed.Add((home, radius));
                        var sr = Sr(fieldGo.transform, "Cloud" + L.name + i, L.order, puffs[rng.Next(puffs.Length)], Sky);
                        sr.color = tint;
                        sr.flipX = rng.NextDouble() < 0.5;
                        sr.transform.localScale = new Vector3(L.scale, L.scale, 1f);
                        list.Add(new CloudSea.Puff { t = sr.transform, home = home, parallax = L.parallax, drift = L.drift });
                    }
                }
            field.puffs = list.ToArray();
            EditorUtility.SetDirty(field);
        }

        /// <summary>A both-axes tiled cloud-sea layer (<see cref="ParallaxLayer.Mode.Tile2D"/>) from a delivered sky texture (FullRect mesh for tiling).</summary>
        static void TileLayer(Transform root, string name, string path, int order, float scroll, int scale, Vector2 drift, Camera cam, Color tint)
        {
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return;
            var st = new TextureImporterSettings();
            imp.ReadTextureSettings(st);
            if (st.spriteMeshType != SpriteMeshType.FullRect || imp.wrapMode != TextureWrapMode.Repeat)
            {
                st.spriteMeshType = SpriteMeshType.FullRect;
                imp.SetTextureSettings(st);
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.SaveAndReimport();
            }
            var s = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (s == null) return;
            var p = Layer(root, name, s, order, ParallaxLayer.Mode.Tile2D, 0f, 1f, scroll, 0f, cam, tint);
            p.pixelScale = scale;
            p.windDrift = drift;
            EditorUtility.SetDirty(p);
        }

        public static void InstallIntoActiveScene()
        {
            WorldBuilder.EnsureSkySortingLayer();
            IslandArtBuilder.EnsureArt();
            var runner = Object.FindFirstObjectByType<GameRunner>();
            var camCtl = Object.FindFirstObjectByType<CameraController>();
            var cam = camCtl != null ? camCtl.GetComponent<Camera>() : Camera.main;
            if (cam != null)
            {
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = IslandArtBuilder.SkyBase;
                EditorUtility.SetDirty(cam);
            }
            BuildSky(cam);

            var runtime = FindOrCreate("Runtime", null).transform;

            var trailsRoot = FindOrCreate("QiTrails", runtime);
            var ts = Ensure<QiTrailSync>(trailsRoot);
            Set(ts, "runner", runner);
            Set(ts, "prefab", AssetDatabase.LoadAssetAtPath<QiTrailView>(WorldPrefabDir + "/QiTrail.prefab"));
            Set(ts, "root", trailsRoot.transform);

            var skyRoot = FindOrCreate("SkyWisps", runtime);
            var sw = Ensure<SkyWispViewSync>(skyRoot);
            Set(sw, "runner", runner);
            Set(sw, "prefab", AssetDatabase.LoadAssetAtPath<WispView>(WorldPrefabDir + "/Wisp.prefab"));
            Set(sw, "root", skyRoot.transform);

            // Sky Paths (ADR 0007): jade paths to the open Islands, from the delivered fx_sky_path_* tiles
            var pathsRoot = FindOrCreate("SkyPaths", runtime);
            var spth = Ensure<SkyPathSync>(pathsRoot);
            Set(spth, "runner", runner);
            Set(spth, "root", pathsRoot.transform);

            var canvas = GameObject.Find("UI/Canvas");
            var bc = Object.FindFirstObjectByType<BuildController>();
            if (canvas != null)
            {
                var old = canvas.transform.Find("BridgePanel");
                if (old != null) Object.DestroyImmediate(old.gameObject);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(UiPrefabDir + "/BridgePanel.prefab"), canvas.transform);
                var panel = go.GetComponent<BridgePanelView>();
                Set(panel, "runner", runner);
                if (bc != null) Set(bc, "bridgePanel", panel);
                var oldShrine = canvas.transform.Find("ShrinePanel");
                if (oldShrine != null) Object.DestroyImmediate(oldShrine.gameObject);
                var sgo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(UiPrefabDir + "/ShrinePanel.prefab"), canvas.transform);
                Set(sgo.GetComponent<ShrinePanelView>(), "runner", runner);
                if (bc != null) Set(bc, "shrinePanel", sgo.GetComponent<ShrinePanelView>());
                sgo.transform.SetSiblingIndex(go.transform.GetSiblingIndex() + 1);
                // the Request panel (ADR 0007 §4) beside the Shrine panel
                var oldReq = canvas.transform.Find("RequestPanel");
                if (oldReq != null) Object.DestroyImmediate(oldReq.gameObject);
                var rgo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(UiPrefabDir + "/RequestPanel.prefab"), canvas.transform);
                Set(rgo.GetComponent<RequestPanelView>(), "runner", runner);
                if (bc != null) Set(bc, "requestPanel", rgo.GetComponent<RequestPanelView>());
                rgo.transform.SetSiblingIndex(sgo.transform.GetSiblingIndex() + 1);
                // keep the bottom bar + hand cursor on top
                var pav = canvas.transform.Find("PavilionPanel");
                if (pav != null) go.transform.SetSiblingIndex(pav.GetSiblingIndex() + 1);
                var bar = Object.FindFirstObjectByType<BottomBarView>();
                if (bar != null) bar.transform.SetAsLastSibling();
                var cursor = canvas.transform.Find("HandCursor");
                if (cursor != null) cursor.SetAsLastSibling();
            }
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        }
    }
}
