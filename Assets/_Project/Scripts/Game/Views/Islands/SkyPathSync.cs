using System.Collections.Generic;
using IdleGrounds.Sim;
using UnityEngine;

namespace IdleGrounds.Game
{
    /// <summary>
    /// Sky Paths (ADR 0007 §1): a jade path to every open Island from its source (<see cref="RegionDef.pathFrom"/>:
    /// an earlier Island, or "shrine" = straight north from the Sky-Bridge Shrine), built from the delivered
    /// FX-007/-008 tiles (fx_sky_path_h / _v: 4-frame ripple; _corner: NE, NW, SW, SE). Visual only: Spirit Bridges
    /// still carry the goods. Paths sit on the Ground layer under the coast and reach <see cref="tuck"/> cells under
    /// both Islands, so only the stretch over the sky shows and it always meets the shore. An Island that opens
    /// while playing raises its path from the source end, with fx_sky_path_raise at the landing. Everything is
    /// rebuilt when the sim or the Island positions change (new game / load).
    /// </summary>
    public class SkyPathSync : MonoBehaviour
    {
        [SerializeField] GameRunner runner;
        [SerializeField] Transform root;
        [Tooltip("Cells the path runs on under each Island's land (hidden by the coast), so it always meets the shore.")]
        [SerializeField] float tuck = 10f;
        [SerializeField] float frameSeconds = 0.16f;
        [Tooltip("Seconds a new path takes to rise from its source to the new Island.")]
        [SerializeField] float raiseSeconds = 1.6f;
        [Tooltip("Ground layer order: under the coast tilemap (-2) and cliff rim (-3), over the sky and the undersides.")]
        [SerializeField] int sortingOrder = -4;

        public const string Layer = "Ground";
        const int H = 0, V = 1, Corner = 2;

        sealed class Path
        {
            public string island;
            public readonly List<SpriteRenderer> tiles = new List<SpriteRenderer>();
            public readonly List<int> kinds = new List<int>();
            public float raiseStart = -1f;
            public Vector3 landing;
        }

        readonly Dictionary<string, Path> paths = new Dictionary<string, Path>();
        readonly Dictionary<string, bool> wasOpen = new Dictionary<string, bool>();
        readonly Stack<SpriteRenderer> pool = new Stack<SpriteRenderer>();
        Simulation boundSim; AreaSpace boundSpace;
        Sprite[] hFrames, vFrames, cornerFrames, raiseFrames;
        int frame = -1;
        SpriteRenderer raiseFx; float raiseFxStart = -1f;

        /// <summary>Islands with a drawn path (tests / shots).</summary>
        public int PathCount => paths.Count;
        public bool HasPath(string island) => paths.ContainsKey(island);
        public int TileCount(string island) => paths.TryGetValue(island, out var p) ? p.tiles.Count : 0;

        void Awake()
        {
            if (runner == null) runner = GameRunner.Instance;
            if (root == null) root = transform;
        }

        bool LoadArt()
        {
            if (hFrames != null) return true;
            var db = runner.Database;
            if (db == null) return false;
            hFrames = db.FxFrames("fx_sky_path_h");
            vFrames = db.FxFrames("fx_sky_path_v");
            cornerFrames = db.FxFrames("fx_sky_path_corner");
            raiseFrames = db.FxFrames("fx_sky_path_raise");
            return hFrames != null && vFrames != null;
        }

        void LateUpdate()
        {
            if (runner == null || runner.Sim == null || runner.Space == null || !LoadArt()) return;
            var sim = runner.Sim;
            if (!ReferenceEquals(sim, boundSim) || !ReferenceEquals(runner.Space, boundSpace))
            {
                boundSim = sim; boundSpace = runner.Space;
                foreach (var p in paths.Values) Release(p);
                paths.Clear(); wasOpen.Clear();
            }
            float now = Time.unscaledTime;
            foreach (var r in runner.Config.regions)
            {
                if (string.IsNullOrEmpty(r.pathFrom)) continue;
                bool open = runner.IsUnlocked(r.key);
                bool known = wasOpen.TryGetValue(r.key, out bool before);
                wasOpen[r.key] = open;
                if (!open) { if (paths.TryGetValue(r.key, out var gone)) { Release(gone); paths.Remove(r.key); } continue; }
                if (paths.ContainsKey(r.key)) continue;
                var p = Build(r);
                if (p == null) continue;
                paths[r.key] = p;
                if (known && !before) Raise(p, now);       // opened while playing (not on load)
            }

            int f = Mathf.FloorToInt(now / frameSeconds);
            bool step = f != frame;
            frame = f;
            foreach (var p in paths.Values)
            {
                int shown = p.tiles.Count;
                if (p.raiseStart >= 0f)
                {
                    float t = (now - p.raiseStart) / raiseSeconds;
                    if (t >= 1f) p.raiseStart = -1f;
                    else shown = Mathf.CeilToInt(t * p.tiles.Count);
                }
                for (int i = 0; i < p.tiles.Count; i++)
                {
                    var sr = p.tiles[i];
                    bool on = i < shown;
                    if (sr.enabled != on) sr.enabled = on;
                    if (!on || !step || p.kinds[i] == Corner) continue;
                    var fr = p.kinds[i] == H ? hFrames : vFrames;
                    sr.sprite = fr[(f + i) % fr.Length];     // the ripple travels along the path
                }
            }
            TickRaiseFx(now);
        }

        // ------------------------------------------------------------------ geometry

        Path Build(RegionDef r)
        {
            var sp = runner.Space;
            var t = sp.IslandRect(r.key);
            var p = new Path { island = r.key };
            if (r.pathFrom == ShrineDef.PathFromShrine)
            {
                // straight north from the Shrine's top edge to the Island's south shore
                var b = runner.Sim.Shrine.Building();
                var def = b != null ? runner.Config.Building(b.type) : null;
                if (b == null || def == null) return null;
                var o = sp.Origin(runner.Sim.Shrine.Area);
                float x = o.x + b.col + def.sizeW * 0.5f, y0 = o.y - b.row;
                float y1 = t.yMin + tuck;
                if (y1 <= y0) return null;
                Segment(p, new Vector2(x, y0), new Vector2(x, y1));
                p.landing = new Vector3(x, t.yMin, 0f);
                return p;
            }
            if (runner.Config.Region(r.pathFrom) == null) return null;
            var s = sp.IslandRect(r.pathFrom);
            Vector2 d = t.center - s.center;
            if (Mathf.Abs(d.x) >= Mathf.Abs(d.y))
            {
                float lo = Mathf.Max(s.yMin, t.yMin) + tuck, hi = Mathf.Min(s.yMax, t.yMax) - tuck;
                float sx = d.x > 0 ? s.xMax - tuck : s.xMin + tuck, tx = d.x > 0 ? t.xMin + tuck : t.xMax - tuck;
                if (hi >= lo)
                {
                    float y = Mathf.Round((lo + hi) * 0.5f) + 0.5f;
                    Segment(p, new Vector2(sx, y), new Vector2(tx, y));
                    p.landing = new Vector3(d.x > 0 ? t.xMin : t.xMax, y, 0f);
                }
                else Elbow(p, new Vector2(sx, s.center.y), t, true, d);
            }
            else
            {
                float lo = Mathf.Max(s.xMin, t.xMin) + tuck, hi = Mathf.Min(s.xMax, t.xMax) - tuck;
                float sy = d.y > 0 ? s.yMax - tuck : s.yMin + tuck, ty = d.y > 0 ? t.yMin + tuck : t.yMax - tuck;
                if (hi >= lo)
                {
                    float x = Mathf.Round((lo + hi) * 0.5f) + 0.5f;
                    Segment(p, new Vector2(x, sy), new Vector2(x, ty));
                    p.landing = new Vector3(x, d.y > 0 ? t.yMin : t.yMax, 0f);
                }
                else Elbow(p, new Vector2(s.center.x, sy), t, false, d);
            }
            return p;
        }

        /// <summary>No overlap on the cross axis: leave along the main axis to the target's centre line, turn, land.</summary>
        void Elbow(Path p, Vector2 start, Rect t, bool horizontalFirst, Vector2 d)
        {
            Vector2 corner = horizontalFirst ? new Vector2(Mathf.Round(t.center.x) + 0.5f, Mathf.Round(start.y) + 0.5f)
                                             : new Vector2(Mathf.Round(start.x) + 0.5f, Mathf.Round(t.center.y) + 0.5f);
            if (horizontalFirst) start.y = corner.y; else start.x = corner.x;
            Segment(p, start, corner - (corner - start).normalized * 0.5f);
            // corner opening toward where we came from + where we go
            bool fromWest = horizontalFirst ? d.x > 0 : false, fromSouth = !horizontalFirst && d.y > 0;
            bool goNorth = horizontalFirst ? d.y > 0 : false, goEast = !horizontalFirst && d.x > 0;
            int idx;
            if (horizontalFirst) idx = goNorth ? (fromWest ? 1 : 0) : (fromWest ? 2 : 3);       // N+W / N+E / S+W / S+E
            else idx = goEast ? (fromSouth ? 3 : 0) : (fromSouth ? 2 : 1);
            AddTile(p, Corner, corner, cornerFrames != null ? cornerFrames[Mathf.Min(idx, cornerFrames.Length - 1)] : hFrames[0]);
            Vector2 end = horizontalFirst ? new Vector2(corner.x, d.y > 0 ? t.yMin + tuck : t.yMax - tuck)
                                          : new Vector2(d.x > 0 ? t.xMin + tuck : t.xMax - tuck, corner.y);
            Segment(p, corner + (end - corner).normalized * 0.5f, end);
            p.landing = horizontalFirst ? new Vector3(corner.x, d.y > 0 ? t.yMin : t.yMax, 0f) : new Vector3(d.x > 0 ? t.xMin : t.xMax, corner.y, 0f);
        }

        /// <summary>2-cell h/v tiles from <paramref name="a"/> to <paramref name="b"/> (axis-aligned), source end first.</summary>
        void Segment(Path p, Vector2 a, Vector2 b)
        {
            bool horiz = Mathf.Abs(b.x - a.x) >= Mathf.Abs(b.y - a.y);
            float len = horiz ? Mathf.Abs(b.x - a.x) : Mathf.Abs(b.y - a.y);
            float dir = horiz ? Mathf.Sign(b.x - a.x) : Mathf.Sign(b.y - a.y);
            int n = Mathf.Max(1, Mathf.CeilToInt(len / 2f));
            for (int i = 0; i < n; i++)
            {
                float c = (i * 2f + 1f) * dir;
                var pos = horiz ? new Vector2(a.x + c, a.y) : new Vector2(a.x, a.y + c);
                AddTile(p, horiz ? H : V, pos, horiz ? hFrames[0] : vFrames[0]);
            }
        }

        void AddTile(Path p, int kind, Vector2 pos, Sprite s)
        {
            var sr = pool.Count > 0 ? pool.Pop() : NewTile();
            sr.gameObject.SetActive(true);
            sr.transform.position = new Vector3(pos.x, pos.y, 0f);
            sr.sprite = s;
            sr.enabled = true;
            p.tiles.Add(sr); p.kinds.Add(kind);
        }

        SpriteRenderer NewTile()
        {
            var go = new GameObject("SkyPathTile");
            go.transform.SetParent(root, false);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sortingLayerName = Layer;
            sr.sortingOrder = sortingOrder;
            return sr;
        }

        void Release(Path p)
        {
            foreach (var sr in p.tiles) { sr.gameObject.SetActive(false); pool.Push(sr); }
            p.tiles.Clear(); p.kinds.Clear();
        }

        // ------------------------------------------------------------------ raise

        void Raise(Path p, float now)
        {
            p.raiseStart = now;
            foreach (var sr in p.tiles) sr.enabled = false;
            if (raiseFrames == null) return;
            if (raiseFx == null)
            {
                var go = new GameObject("SkyPathRaise");
                go.transform.SetParent(root, false);
                raiseFx = go.AddComponent<SpriteRenderer>();
                raiseFx.sortingLayerName = "FX";
            }
            raiseFx.transform.position = p.landing;
            raiseFx.gameObject.SetActive(true);
            raiseFxStart = now + raiseSeconds * 0.8f;     // the landing glow plays as the path arrives
            raiseFx.enabled = false;
        }

        void TickRaiseFx(float now)
        {
            if (raiseFx == null || raiseFxStart < 0f) return;
            if (now < raiseFxStart) return;
            int i = Mathf.FloorToInt((now - raiseFxStart) / 0.1f);
            if (i >= raiseFrames.Length) { raiseFx.gameObject.SetActive(false); raiseFxStart = -1f; return; }
            raiseFx.enabled = true;
            raiseFx.sprite = raiseFrames[i];
        }
    }
}
