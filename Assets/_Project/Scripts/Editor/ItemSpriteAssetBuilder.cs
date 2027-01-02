using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IdleGrounds.Game;
using IdleGrounds.Sim;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;

namespace IdleGrounds.Editor
{
    /// <summary>
    /// Builds the TMP sprite asset for inline item icons from the delivered item art (Art/Incoming/items/item_&lt;key&gt;.png),
    /// one 32 px cell per item of game-data.json, point-filtered. Sprites are named "item_&lt;key&gt;" (&lt;sprite name="item_wood"&gt;).
    /// It is the TMP default sprite asset; the emoji asset is its fallback and keeps serving everything without item art.
    /// New items are picked up on every run (also run by "Integrate Incoming Art" and the emoji sprite asset menu).
    /// </summary>
    public static class ItemSpriteAssetBuilder
    {
        public const string Dir = "Assets/_Project/Art/Sprites/Items/";
        public const string PngPath = Dir + "item_text_atlas.png";
        public const string AssetPath = Dir + "ItemSprites.asset";
        const string EmojiAssetPath = "Assets/_Project/Art/Sprites/Emoji/EmojiSprites.asset";
        const string ItemArtDir = ArtIntake.IncomingDir + "items";
        const string DataPath = "Assets/_Project/Data/Source/game-data.json";
        const string SettingsPath = "Assets/TextMesh Pro/Resources/TMP Settings.asset";
        const int Cell = 32, Pad = 1, Step = Cell + 2 * Pad, Cols = 8;

        [Serializable] class Entry { public string key; public string emoji; }
        [Serializable] class Wrapper { public Entry[] items; }

        [MenuItem("Idle Grounds/Art/Build TMP Item Sprite Asset")]
        public static void Build()
        {
            var root = Directory.GetParent(Application.dataPath).FullName;
            var config = GameConfigJson.Load(File.ReadAllText(Path.Combine(root, DataPath)));
            var art = FindArt();
            var items = config.items.Where(i => art.ContainsKey(i.key)).ToList();
            foreach (var i in config.items.Where(i => !art.ContainsKey(i.key)))
                Debug.Log($"ItemSpriteAssetBuilder: no art for item '{i.key}' (its text icon stays the emoji; add it to tools/emoji-atlas/emoji-manifest.json)");

            // emoji that something else than an item also uses keep their emoji glyph when written raw in a data string
            var manifest = JsonUtility.FromJson<Wrapper>("{\"items\":" + File.ReadAllText(Path.Combine(root, "tools", "emoji-atlas", "emoji-manifest.json")) + "}").items;
            var taken = new HashSet<uint>(manifest.Where(e => !e.key.StartsWith("item_") && !e.key.StartsWith("ui_quest_")).Select(e => Codepoint(e.emoji)));

            int rows = Mathf.Max(1, (items.Count + Cols - 1) / Cols), w = Cols * Step, h = rows * Step;
            var pixels = new Color32[w * h];
            var rects = new List<GlyphRect>();
            for (int n = 0; n < items.Count; n++)
            {
                int x = n % Cols * Step + Pad, y = h - (n / Cols + 1) * Step + Pad;
                var src = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                src.LoadImage(File.ReadAllBytes(art[items[n].key].path));
                int sw = src.width / art[items[n].key].frames, sh = src.height;
                var sp = src.GetPixels32();
                for (int py = 0; py < Cell; py++)
                    for (int px = 0; px < Cell; px++)          // nearest, first frame
                        pixels[(y + py) * w + x + px] = sp[py * sh / Cell * src.width + px * sw / Cell];
                UnityEngine.Object.DestroyImmediate(src);
                rects.Add(new GlyphRect(x, y, Cell, Cell));
            }
            var atlas = new Texture2D(w, h, TextureFormat.RGBA32, false);
            atlas.SetPixels32(pixels);
            Directory.CreateDirectory(Dir);
            var png = atlas.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(atlas);
            if (!File.Exists(PngPath) || !File.ReadAllBytes(PngPath).SequenceEqual(png)) File.WriteAllBytes(PngPath, png);
            AssetDatabase.ImportAsset(PngPath, ImportAssetOptions.ForceUpdate);
            var ti = (TextureImporter)AssetImporter.GetAtPath(PngPath);
            ti.textureType = TextureImporterType.Default;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.filterMode = FilterMode.Point;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;
            ti.SaveAndReimport();
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(PngPath);

            var sa = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(AssetPath);
            if (sa == null)
            {
                sa = ScriptableObject.CreateInstance<TMP_SpriteAsset>();
                AssetDatabase.CreateAsset(sa, AssetPath);
                var mat = new Material(Shader.Find("TextMeshPro/Sprite")) { name = "ItemSprites Material" };
                AssetDatabase.AddObjectToAsset(mat, sa);
                sa.material = mat;
            }
            { var vso = new SerializedObject(sa); var vp = vso.FindProperty("m_Version"); if (vp != null) { vp.stringValue = "1.1.0"; vso.ApplyModifiedPropertiesWithoutUndo(); } }
            sa.spriteSheet = tex;
            sa.material.SetTexture(ShaderUtilities.ID_MainTex, tex);

            // The face is the art cell (pointSize 32). Glyph scale 8/7 = 1 art px per screen px at 28 px text, the raster
            // size of the default body font (Jersey 10); other sizes scale the icon with the text.
            const float scale = 32f / 28f;
            sa.spriteGlyphTable.Clear();
            sa.spriteCharacterTable.Clear();
            var used = new HashSet<uint>();
            uint pua = 0xF000;
            for (int n = 0; n < items.Count; n++)
            {
                var g = new TMP_SpriteGlyph
                {
                    index = (uint)n,
                    metrics = new GlyphMetrics(Cell, Cell, 0f, 24f, Cell + 1),   // sits 8 texels below the baseline, centred on the caps
                    glyphRect = rects[n],
                    scale = scale,
                    atlasIndex = 0,
                };
                sa.spriteGlyphTable.Add(g);
                uint cp = string.IsNullOrEmpty(items[n].emoji) ? 0 : Codepoint(items[n].emoji);
                if (cp == 0 || taken.Contains(cp) || !used.Add(cp)) cp = pua++;
                sa.spriteCharacterTable.Add(new TMP_SpriteCharacter(cp, g) { name = "item_" + items[n].key, scale = 1f });
            }
            sa.faceInfo = new FaceInfo { pointSize = Cell, scale = 1f, lineHeight = Cell, ascentLine = 24f, baseline = 0f, descentLine = -8f };
            var emoji = AssetDatabase.LoadAssetAtPath<TMP_SpriteAsset>(EmojiAssetPath);
            sa.fallbackSpriteAssets = emoji != null ? new List<TMP_SpriteAsset> { emoji } : new List<TMP_SpriteAsset>();
            sa.UpdateLookupTables();
            EditorUtility.SetDirty(sa);

            var settings = AssetDatabase.LoadAssetAtPath<TMP_Settings>(SettingsPath);
            if (settings != null)
            {
                var so = new SerializedObject(settings);
                so.FindProperty("m_defaultSpriteAsset").objectReferenceValue = sa;
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(settings);
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"ItemSpriteAssetBuilder: {sa.spriteCharacterTable.Count} item sprites ({w}x{h}) -> {AssetPath}; default sprite asset set");
        }

        static uint Codepoint(string emoji) => (uint)char.ConvertToUtf32(emoji, 0);   // base codepoint (VS16 ignored)

        static Dictionary<string, (string path, int frames, int density)> FindArt()
        {
            var map = new Dictionary<string, (string path, int frames, int density)>();
            if (!Directory.Exists(ItemArtDir)) return map;
            foreach (var file in Directory.GetFiles(ItemArtDir, "item_*.png").OrderBy(f => f, StringComparer.Ordinal))
            {
                string key = ArtIntake.ParseName(Path.GetFileNameWithoutExtension(file), out int frames, out _, out _, out int density).Substring(5);
                if (!map.TryGetValue(key, out var had) || density < had.density)     // the 32 px file is the text cell's own size
                    map[key] = (file, Mathf.Max(1, frames), density);
            }
            return map;
        }
    }
}
