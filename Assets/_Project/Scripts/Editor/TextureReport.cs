using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace IdleGrounds.Editor
{
    /// <summary>
    /// Runtime texture memory of the game (performance review): every texture Game.unity or a Resources folder pulls into a
    /// build, with its imported size in the format it has in memory. All 11 Islands sit in the one scene, so all of it is
    /// loaded for the whole run. Writes <c>Logs/bg/textures.csv</c> and logs the total per folder.
    /// </summary>
    public static class TextureReport
    {
        const string ScenePath = "Assets/_Project/Scenes/Game.unity";
        public const string OutPath = "Logs/bg/textures.csv";

        [MenuItem("Idle Grounds/Project/Texture Memory Report")]
        public static void Run()
        {
            var paths = new HashSet<string>(AssetDatabase.GetDependencies(ScenePath, true));
            foreach (var p in AssetDatabase.GetAllAssetPaths())
                if (p.StartsWith("Assets/") && p.Contains("/Resources/") && !AssetDatabase.IsValidFolder(p)) paths.UnionWith(AssetDatabase.GetDependencies(p, true));
            var rows = new List<(string path, Texture2D t, long bytes)>();
            foreach (var p in paths.Where(p => !p.EndsWith(".unity") && !p.EndsWith(".prefab")))       // textures live in image / font / sprite assets
                foreach (var o in AssetDatabase.LoadAllAssetsAtPath(p))
                    if (o is Texture2D t) rows.Add((p, t, Bytes(t)));
            rows.Sort((a, b) => b.bytes != a.bytes ? b.bytes.CompareTo(a.bytes) : string.CompareOrdinal(a.path, b.path));

            var sb = new StringBuilder("bytes,width,height,format,mips,readable,name,path\n");
            foreach (var (path, t, bytes) in rows)
                sb.Append(string.Join(",", bytes, t.width, t.height, t.format, t.mipmapCount, t.isReadable, t.name, path)).Append('\n');
            Directory.CreateDirectory(Path.GetDirectoryName(OutPath));
            File.WriteAllText(OutPath, sb.ToString());

            foreach (var g in rows.GroupBy(r => Group(r.path)).OrderByDescending(g => g.Sum(r => r.bytes)))
                Debug.Log($"TextureReport: {Mb(g.Sum(r => r.bytes))} MB  {g.Count()} texture(s)  {g.Key}");
            Debug.Log($"TextureReport: {Mb(rows.Sum(r => r.bytes))} MB  {rows.Count} texture(s)  TOTAL -> {OutPath}");
        }

        /// <summary>Bytes on the GPU: every mip in the texture's own format, doubled when a CPU copy is kept (Read/Write).</summary>
        public static long Bytes(Texture2D t)
        {
            long n = 0;
            for (int m = 0; m < t.mipmapCount; m++)
                n += GraphicsFormatUtility.ComputeMipmapSize(Mathf.Max(1, t.width >> m), Mathf.Max(1, t.height >> m), t.graphicsFormat);
            return t.isReadable ? n * 2 : n;
        }

        static string Mb(long b) => (b / 1048576f).ToString("0.00", CultureInfo.InvariantCulture);

        static string Group(string p)
        {
            string file = Path.GetFileName(p);
            foreach (var pre in new[] { "veil_halo_", "veil_mask_", "veil_", "coast_wall_", "coast_edge_", "coast_ground_" }) if (file.StartsWith(pre)) return pre + "*";
            return Path.GetDirectoryName(p).Replace('\\', '/');
        }
    }
}
