using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace IdleGrounds.Editor
{
    /// <summary>
    /// Per-Island decor art keys from <c>Assets/_Project/Art/Islands/island-decor.json</c> (ART-SPEC §3.8 snowy Fishing:
    /// snowy pines and snow props replace the green deco trees and bushes). Keys are Art/Incoming keys; a key that is
    /// not delivered falls back to the default art in the builder that asks.
    /// </summary>
    public static class IslandDecor
    {
        public const string Path = IslandArtBuilder.IslandDir + "/island-decor.json";

        /// <summary>trees / props: coast-margin decor (IslandCoastBuilder.BuildBoundary; trees default to deco_tree, noTrees = none,
        /// treeFrames = the variants used, all when empty); cover: the small pieces of its clusters, frames of the Island's own flower /
        /// scatter strips as "flowers:0,1,2" (never a frame that looks like one of its resource nodes); lip: the Island's own W / E / N edge lip
        /// (frames as island_edge_lip, used as drawn instead of the recoloured shared lip; IslandDressingBuilder.EdgeLipTiles);
        /// floes: loose ice floes stamped on the pond water (IslandDressingBuilder.EnsurePond); bigProps: 2-cell-wide props mixed into
        /// the prop spots (IslandCoastBuilder.BuildBoundary); swaps: this Island's own art for a shared node / fixture key
        /// (ArtIntake.Integrate, e.g. fix_spring -> fix_spring_snow; the "_flow" loop of the swapped key comes with it);
        /// iceHoles: 2-frame ice-fishing hole sprites laid on the pond ice shelf (IslandDressingBuilder, FrameFlicker); underside: the
        /// Island's own hanging piece instead of vines / roots, hanging: which shared plants may hang there ("roots", "vines"; none when
        /// empty: bare rock) (IslandCoastBuilder.BuildUnderside); snowfall: fx key of the overlay
        /// (SnowfallOverlay, hidden under Motion: calm); rare: "&lt;large|medium|small&gt;:&lt;frame&gt;:&lt;max&gt;", landmarks of the §3.11.5 scenery
        /// that may stand only a few times; floor: frames of the small sheet that also grow on the play square (never one that looks
        /// like a resource node); medium: an existing sheet used as the Island's medium scenery (Fishing: deco_snow_props) (IslandProps).</summary>
        [System.Serializable] public class Entry { public string island; public string trees; public bool noTrees; public int[] treeFrames; public string[] cover; public string[] hanging; public string props; public string bigProps; public string lip; public string floes; public string iceHoles; public string underside; public string snowfall; public KeySwap[] swaps; public string[] rare; public int[] floor; public string medium; }
        [System.Serializable] public class KeySwap { public string key; public string with; }
        [System.Serializable] class FileData { public Entry[] islands; }

        static Entry[] Load()
        {
            if (!File.Exists(Path)) return new Entry[0];
            var d = JsonUtility.FromJson<FileData>(File.ReadAllText(Path));
            return d?.islands ?? new Entry[0];
        }

        /// <summary>Decor keys of one Island (null when it has none).</summary>
        public static Entry For(string island)
        {
            foreach (var e in Load()) if (e != null && e.island == island) return e;
            return null;
        }

        /// <summary>The Island's own key for a shared art key (island-decor.json "swaps"), or null.</summary>
        public static string Swap(string island, string key)
        {
            var e = For(island);
            if (e?.swaps == null) return null;
            foreach (var w in e.swaps) if (w != null && w.key == key && !string.IsNullOrEmpty(w.with)) return w.with;
            return null;
        }

        /// <summary>Every decor key named in the file (ArtIntake counts them as consumed).</summary>
        public static IEnumerable<string> AllKeys()
        {
            foreach (var e in Load())
            {
                if (e == null) continue;
                if (!string.IsNullOrEmpty(e.trees)) yield return e.trees;
                if (!string.IsNullOrEmpty(e.props)) yield return e.props;
                if (!string.IsNullOrEmpty(e.lip)) yield return e.lip;
                if (!string.IsNullOrEmpty(e.floes)) yield return e.floes;
                if (!string.IsNullOrEmpty(e.bigProps)) yield return e.bigProps;
                if (!string.IsNullOrEmpty(e.iceHoles)) yield return e.iceHoles;
                if (!string.IsNullOrEmpty(e.underside)) yield return e.underside;
                if (!string.IsNullOrEmpty(e.snowfall)) yield return e.snowfall;
                if (e.swaps != null) foreach (var w in e.swaps) if (w != null && !string.IsNullOrEmpty(w.with)) { yield return w.with; yield return w.with + "_flow"; }
            }
        }

        /// <summary>The delivered file of an Art/Incoming key (<c>&lt;key&gt;_&lt;W&gt;x&lt;H&gt;[_&lt;n&gt;f].png</c>) in a category folder, or null.</summary>
        public static string IncomingFile(string key, string category)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string dir = "Assets/_Project/Art/Incoming/" + category;
            if (!Directory.Exists(dir)) return null;
            var rx = new System.Text.RegularExpressions.Regex("^" + System.Text.RegularExpressions.Regex.Escape(key) + @"_\d+x\d+(_\d+f)?\.png$");
            foreach (var f in Directory.GetFiles(dir, key + "_*.png"))
                if (rx.IsMatch(System.IO.Path.GetFileName(f))) return f.Replace('\\', '/');
            return null;
        }
    }
}
