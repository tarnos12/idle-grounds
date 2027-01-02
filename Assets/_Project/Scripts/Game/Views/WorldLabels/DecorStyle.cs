using UnityEngine;
using UnityEngine.Tilemaps;

namespace IdleGrounds.Game
{
    /// <summary>
    /// World value key, applied once to every Island (locked ones too):
    /// <list type="bullet">
    /// <item><b>Calmer ground (VP-33, owner pick vp_mood = ground, 2026-10-21):</b> the floor of an Island (<see cref="GroundMaps"/>:
    /// fill, coast, patches, lip) is multiplied by a per-Island tint that lowers the value and the
    /// chroma of its dominant colour, so buildings, resource nodes and dropped items stand out. Multiply can only darken:
    /// Volcano (already near black) is left as it is; the lasting fix is calmer ground-fill art (ART-SPEC requests
    /// island_*_ground_fill_32x32_3f, mid value band, lower chroma).</item>
    /// <item><b>Decor (VP-15):</b> scatter / flower dressing, coast-margin props and deco trees are one value step darker, so
    /// decor never reads as something to click; interactable nodes keep full value.</item>
    /// <item><b>Stone (<see cref="StoneTint"/>):</b> cliff walls, side faces, the path and the pond follow the floor's value but keep
    /// their hue. The ground tint corrects the hue of one fill texture; laid over the whole layer it turned rock violet and
    /// bushes blue. The wall's top crust takes the ground tint when the wall is composed (CoastCurves.BuildWalls).</item>
    /// </list>
    /// </summary>
    public class DecorStyle : MonoBehaviour
    {
        /// <summary>Multiply tint for decor: about one palette value step darker, hue kept.</summary>
        public static readonly Color DecorTint = new Color(0.84f, 0.84f, 0.84f, 1f);
        static readonly string[] DecorMaps = { "Scatter", "Flowers" };
        /// <summary>The floor: tilemaps drawn from the Island's ground fill colours.</summary>
        static readonly string[] GroundMaps = { "Ground", "Coast", "Value", "Macro", "FieldBase", "PatchA", "PatchB", "CoastLip" };
        /// <summary>Root of the coast-margin decor sprites (IslandCoastBuilder.BuildBoundary).</summary>
        const string DecorRoot = "Boundary";

        public static bool IsGround(string map) =>
            System.Array.IndexOf(GroundMaps, map) >= 0 || (map.StartsWith("Auto_") && map != "Auto_water");

        /// <summary>
        /// Per-Island ground tint (multiply). Targets from the dominant ground colour in the 2026-10-21 shots: Center grass
        /// (134,179,74) to ~(106,134,72); Farm sand (217,164,92) to ~(176,139,92); Mine slate (74,80,104) to ~(70,74,88);
        /// Fishing (183,188,205) to ~(157,160,170); Grove teal (31,107,87) to ~(31,90,80); Celestial marble (232,236,243)
        /// to ~(183,189,204) = P06. Volcano is already darker than the target band.
        /// </summary>
        public static Color GroundTint(string island)
        {
            switch (island)
            {
                case "center": return new Color(0.79f, 0.75f, 0.97f, 1f);
                case "farm": return new Color(0.81f, 0.85f, 1.00f, 1f);
                case "mine": return new Color(0.95f, 0.93f, 0.85f, 1f);
                case "fishing": return new Color(0.86f, 0.85f, 0.83f, 1f);
                case "grove": return new Color(1.00f, 0.84f, 0.92f, 1f);
                case "celestial": return new Color(0.79f, 0.80f, 0.84f, 1f);
                default: return Color.white;      // volcano + Islands without a tuned key
            }
        }

        /// <summary>Tint of cliffs, path and pond: the ground tint where it is (nearly) neutral, else only its brightness.</summary>
        public static Color StoneTint(string island)
        {
            var g = GroundTint(island);
            float range = Mathf.Max(g.r, g.g, g.b) - Mathf.Min(g.r, g.g, g.b);
            return range <= NeutralRange ? g : Grey(g);
        }

        const float NeutralRange = 0.105f;
        static readonly string[] StoneMaps = { "CliffRim", "CoastSide", "SideWallW", "SideWallE", "SideWallWFoot", "SideWallEFoot", "Path", "Water", "Auto_water" };

        /// <summary>Layers of an Island with its own ground texture that keep their colours (TexGround / TexPatch / TexField are in no list).</summary>
        static readonly string[] Untinted = { "Value", "CliffRim", "CoastSide" };

        bool done;
        int tries;

        void LateUpdate()
        {
            if (done || ++tries > 600) return;
            var islands = FindObjectsByType<Island>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            if (islands.Length == 0) return;
            foreach (var isl in islands) Apply(isl);
            done = true;
        }

        static void TintSprites(Transform root, Color tint)
        {
            if (root == null) return;
            foreach (Transform t in root)
            {
                var sr = t.GetComponent<SpriteRenderer>();
                if (sr != null) sr.color = Mul(sr.color, tint);
            }
        }

        static Color Grey(Color c) { float v = (c.r + c.g + c.b) / 3f; return new Color(v, v, v, 1f); }

        static Color Mul(Color a, Color b) => new Color(a.r * b.r, a.g * b.g, a.b * b.b, a.a);

        /// <summary>Multiply one Island's ground and decor layers by its tints (call once per Island).</summary>
        public static void Apply(Island isl)
        {
            Color ground = GroundTint(isl.islandKey), stone = StoneTint(isl.islandKey);
            bool textured = isl.transform.Find("Dressing/TexGround") != null;      // ART-SPEC 3.11: textures are shown as delivered
            foreach (var tm in isl.GetComponentsInChildren<Tilemap>(true))
            {
                string map = tm.gameObject.name;
                if (textured && System.Array.IndexOf(Untinted, map) >= 0) continue;
                if (IsGround(map)) tm.color = Mul(tm.color, ground);
                else if (System.Array.IndexOf(StoneMaps, map) >= 0) tm.color = Mul(tm.color, stone);
                else if (System.Array.IndexOf(DecorMaps, map) >= 0) tm.color = Mul(tm.color, DecorTint);
            }
            TintSprites(isl.transform.Find(DecorRoot), DecorTint);
            TintSprites(isl.transform.Find("Dressing/IceHoles"), stone);      // part of the pond's ice shelf
        }
    }
}
