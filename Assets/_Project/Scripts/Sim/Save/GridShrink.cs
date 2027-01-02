using System;
using System.Collections.Generic;

namespace IdleGrounds.Sim
{
    /// <summary>
    /// ADR 0008: moves a save from a larger build grid onto the current one without losing anything the player owns.
    /// NOT wired into <see cref="SaveCodec"/> yet (the grid is still 93 everywhere): the schema 6 migration calls
    /// <see cref="Apply"/> after the older migrations and before the sanitiser. Rules, per Island:
    /// <list type="number">
    /// <item>fixed buildings (Altar, Dragon, Shrine, requesters) go to their new anchors first;</item>
    /// <item>player buildings that stand together move together: a building near a landmark (Altar, a generator field, the
    /// spring, the pond) keeps its place relative to it, the rest of its group takes the group's shift;</item>
    /// <item>whatever does not fit there takes the nearest legal free spot, big buildings first; then any other open Island
    /// (its links and bridge pair are cleared); what still has no room is returned in <see cref="Result.parked"/>;</item>
    /// <item>loose items, half-chopped node drops, wisps and sky cargo are kept and moved along.</item>
    /// </list>
    /// </summary>
    public static class GridShrink
    {
        public sealed class Result
        {
            /// <summary>Buildings that kept their exact place relative to their landmark / group, were moved nearby, or changed Island.</summary>
            public int kept, nudged, otherIsland;
            /// <summary>Buildings with no legal spot on any open Island, whole with their contents (never dropped silently).</summary>
            public readonly List<(string area, Building b)> parked = new List<(string, Building)>();
        }

        /// <summary>A landmark of one Island: its middle cell before and now.</summary>
        struct Mark { public double r0, c0, r1, c1; }

        const int MarkReach = 12, GroupGap = 4;

        public static Result Apply(GameState s, GameConfig cfg, int oldCells)
        {
            var res = new Result();
            int n = cfg.grid.cells;
            if (oldCells <= n) return res;
            cfg.Build();
            var homeless = new List<(string area, Building b)>();
            var used = new Dictionary<string, Map>();
            foreach (var a in s.areas)
                if (a != null && cfg.Region(a.key) != null) used[a.key] = MoveArea(a, cfg, oldCells, res, homeless);

            foreach (var (from, b) in homeless)
            {
                bool done = false;
                foreach (var a in s.areas)
                {
                    if (a == null || a.key == from || !used.TryGetValue(a.key, out var m) || !s.world.IsUnlocked(a.key) || b.pairIsland == a.key) continue;
                    if (!m.Nearest(b.type, n - 8, n / 2, out int r, out int c)) continue;
                    Unhook(s, from, b);
                    int id = a.nextBuildId;
                    foreach (var x in a.buildings) if (x.id >= id) id = x.id + 1;
                    b.id = id; a.nextBuildId = id + 1;
                    b.row = r; b.col = c; b.links?.Clear();
                    a.buildings.Add(b); m.Put(b.type, r, c);
                    res.otherIsland++; done = true;
                    break;
                }
                if (!done) { Unhook(s, from, b); b.links?.Clear(); res.parked.Add((from, b)); }
            }

            // cargo in the sky: the Islands' world places changed too, so it lands beside the bridge it was flying to
            if (s.skyWisps != null)
            {
                foreach (var w in s.skyWisps)
                {
                    if (w == null || w.item == null) continue;
                    var a = s.Area(w.toIsland) ?? s.Area(w.fromIsland);
                    if (a == null || !used.ContainsKey(a.key)) continue;
                    var b = a.BuildingById(a.key == w.toIsland ? w.toId : w.fromId);
                    for (int i = 0; i < Math.Max(1, w.qty); i++) DropNear(a, cfg, used[a.key], w.item, b != null ? b.row + 1 : n / 2, b != null ? b.col : n / 2);
                }
                s.skyWisps.Clear();
            }
            s.gridCells = n;
            return res;
        }

        // ---------------------------------------------------------------- one Island

        static Map MoveArea(AreaState a, GameConfig cfg, int old, Result res, List<(string, Building)> homeless)
        {
            var m = new Map(cfg, a.key);
            var marks = Marks(a.key, cfg, old);
            var all = a.buildings;
            a.buildings = new List<Building>();
            foreach (var fx in cfg.Region(a.key).fixtures)
            {
                var z = cfg.ZoneRects(fx.zone)[0];
                m.Block(z.r0 + (z.r1 - z.r0 + 1 - fx.size) / 2, z.c0 + (z.c1 - z.c0 + 1 - fx.size) / 2, fx.size, fx.size);
            }
            var mine = new List<Building>();
            var npcs = new List<Building>();
            foreach (var b in all)
            {
                if (b == null) continue;
                var d = cfg.Building(b.type);
                if (d == null) { a.buildings.Add(b); continue; }        // unknown type: the sanitiser decides
                if (!IsFixed(d)) { mine.Add(b); continue; }
                if (cfg.RequesterOfType(b.type) != null) { npcs.Add(b); continue; }
                FixedSpot(cfg, b, d, out int r, out int c);
                b.row = r; b.col = c;
                a.buildings.Add(b); m.Put(b.type, r, c);
            }

            foreach (var b in npcs)
            {
                var rq = cfg.RequesterOfType(b.type);
                if (!m.Nearest(b.type, rq.row, rq.col, out int r, out int c)) { r = rq.row; c = rq.col; }
                b.row = r; b.col = c;
                a.buildings.Add(b); m.Put(b.type, r, c);
            }

            // where each building would like to stand
            var want = new Dictionary<Building, (int r, int c)>();
            foreach (var g in Groups(mine, cfg))
            {
                double r0 = double.MaxValue, c0 = double.MaxValue, r1 = double.MinValue, c1 = double.MinValue;
                (double r, double c)? shift = null; double best = MarkReach;
                foreach (var b in g)
                {
                    var (w, h) = cfg.BuildingSize(b.type);
                    r0 = Math.Min(r0, b.row); c0 = Math.Min(c0, b.col); r1 = Math.Max(r1, b.row + h); c1 = Math.Max(c1, b.col + w);
                    if (Near(marks, b.row + h / 2.0, b.col + w / 2.0, out var mk, out double dist) && dist < best) { best = dist; shift = (mk.r1 - mk.r0, mk.c1 - mk.c0); }
                }
                var gs = shift ?? (MapCell((r0 + r1) / 2, cfg, old) - (r0 + r1) / 2, MapCell((c0 + c1) / 2, cfg, old) - (c0 + c1) / 2);
                foreach (var b in g)
                {
                    var (w, h) = cfg.BuildingSize(b.type);
                    var sh = Near(marks, b.row + h / 2.0, b.col + w / 2.0, out var mk, out _) ? (mk.r1 - mk.r0, mk.c1 - mk.c0) : gs;
                    want[b] = ((int)Math.Round(b.row + sh.Item1), (int)Math.Round(b.col + sh.Item2));
                }
            }

            // 1st pass: everything that fits exactly where it wants to be; 2nd: the nearest legal spot, big ones first
            var late = new List<Building>();
            foreach (var b in mine)
            {
                var (r, c) = want[b];
                if (m.Fits(b.type, r, c)) { Set(a, m, b, r, c); res.kept++; } else late.Add(b);
            }
            int Cells(Building b) { var (w, h) = cfg.BuildingSize(b.type); return w * h; }
            late.Sort((x, y) => { int k = Cells(y).CompareTo(Cells(x)); return k != 0 ? k : x.id.CompareTo(y.id); });
            foreach (var b in late)
            {
                var (r, c) = want[b];
                if (m.Nearest(b.type, r, c, out int nr, out int nc)) { Set(a, m, b, nr, nc); res.nudged++; }
                else homeless.Add((a.key, b));
            }

            // loose items + what was already knocked off half-chopped nodes (the nodes themselves are refilled at boot)
            double cell = cfg.grid.cell;
            if (a.ground != null)
                foreach (var g in a.ground)
                {
                    if (g == null) continue;
                    var (x, y) = MovePx(g.x, g.y, marks, cfg, old);
                    (g.x, g.y) = m.OpenPx(x, y);
                }
            if (a.nodes != null)
            {
                foreach (var nd in a.nodes)
                    if (nd?.pending != null)
                    {
                        var (x, y) = MovePx((nd.col + nd.size / 2.0) * cell, (nd.row + nd.size / 2.0) * cell, marks, cfg, old);
                        foreach (var e in nd.pending) for (int i = 0; i < e.qty; i++) DropNear(a, cfg, m, e.item, (int)(y / cell), (int)(x / cell));
                    }
                a.nodes.Clear();
            }
            a.spawnQueue?.Clear(); a.enemies?.Clear(); a.enemyRespawns?.Clear(); a.genTimers?.Clear();
            if (a.wisps != null)
                foreach (var w in a.wisps)
                {
                    if (w == null) continue;
                    (w.x, w.y) = MovePx(w.x, w.y, marks, cfg, old);
                    w.x0 = w.x; w.y0 = w.y; w.t0 = double.NaN;      // the sanitiser restarts the flight from here
                }
            return m;
        }

        static void Set(AreaState a, Map m, Building b, int r, int c) { b.row = r; b.col = c; a.buildings.Add(b); m.Put(b.type, r, c); }

        static bool IsFixed(BuildingDef d) => d.indestructible || d.requester || d.key == "center" || d.key == "dragon";

        static void FixedSpot(GameConfig cfg, Building b, BuildingDef d, out int r, out int c)
        {
            var (w, h) = cfg.BuildingSize(b.type);
            int n = cfg.grid.cells;
            if (b.type == cfg.balance.shrine.building) { r = cfg.balance.shrine.row; c = cfg.balance.shrine.col; return; }
            if (b.type == "dragon") { var z = cfg.ZoneRects("cornerTL")[0]; r = z.r0 + (z.r1 - z.r0 + 1 - h) / 2; c = z.c0 + (z.c1 - z.c0 + 1 - w) / 2; return; }
            r = (n - h) / 2; c = (n - w) / 2;
        }

        /// <summary>Landmarks: the Island's middle (Altar, pond, peach tree) and every generator field / fixture / enemy zone. The old
        /// places are the 93-cell layout's (the only grid ever shipped), scaled for any other size.</summary>
        static List<Mark> Marks(string key, GameConfig cfg, int old)
        {
            double k = old / 93.0, mid = cfg.grid.cells / 2.0;
            var l = new List<Mark>();
            void Zone(string zone, double r, double c)
            {
                var z = cfg.ZoneRects(zone);
                if (z.Count > 0) l.Add(new Mark { r0 = r * k, c0 = c * k, r1 = (z[0].r0 + z[0].r1 + 1) / 2.0, c1 = (z[0].c0 + z[0].c1 + 1) / 2.0 });
            }
            if (key == "center" || key == "fishing") l.Add(new Mark { r0 = old / 2.0, c0 = old / 2.0, r1 = mid, c1 = mid });
            if (key == "center")
            {
                Zone("clayField", 80.5, 80.5); Zone("quarryField", 80.5, 12.5); Zone("woodField", 16.5, 44.5);
                Zone("cornerTL", 12.5, 12.5); Zone("cornerTR", 12.5, 80.5);
            }
            else if (key == "fishing") Zone("springField", 12.5, 12.5);
            else if (key == "farm") Zone("sandField", 46.5, 18.5);
            return l;
        }

        static bool Near(List<Mark> marks, double r, double c, out Mark best, out double dist)
        {
            best = default; dist = double.MaxValue;
            foreach (var m in marks)
            {
                double d = Math.Max(Math.Abs(r - m.r0), Math.Abs(c - m.c0));
                if (d < dist) { dist = d; best = m; }
            }
            return dist <= MarkReach;
        }

        /// <summary>Old cell coordinate → new one, piecewise linear: edge band → edge band, field → field (so a rim base stays on the rim).</summary>
        static double MapCell(double v, GameConfig cfg, int old)
        {
            double n = cfg.grid.cells, b0 = 25.0 * old / 93.0, b1 = cfg.ZoneRects("centre")[0].r0;
            if (v < b0) return v * b1 / b0;
            if (v > old - b0) return n - (old - v) * b1 / b0;
            return b1 + (v - b0) * (n - 2 * b1) / (old - 2 * b0);
        }

        static (double x, double y) MovePx(double x, double y, List<Mark> marks, GameConfig cfg, int old)
        {
            double cell = cfg.grid.cell, r = y / cell, c = x / cell;
            if (Near(marks, r, c, out var m, out _)) { r += m.r1 - m.r0; c += m.c1 - m.c0; }
            else { r = MapCell(r, cfg, old); c = MapCell(c, cfg, old); }
            double px = cfg.grid.PlayPx;
            return (Math.Max(4, Math.Min(px - 4, c * cell)), Math.Max(4, Math.Min(px - 4, r * cell)));
        }

        static void DropNear(AreaState a, GameConfig cfg, Map m, string item, int row, int col)
        {
            a.ground ??= new List<GroundItem>();
            int id = Math.Max(1, a.nextGroundId);
            foreach (var g in a.ground) if (g != null && g.id >= id) id = g.id + 1;
            var (x, y) = m.OpenPx((col + 0.5) * cfg.grid.cell, (row + 0.5) * cfg.grid.cell);
            a.ground.Add(new GroundItem { id = id, item = item, x = x, y = y });
            a.nextGroundId = id + 1;
        }

        /// <summary>Buildings closer than <see cref="GroupGap"/> cells to each other form one group.</summary>
        static List<List<Building>> Groups(List<Building> l, GameConfig cfg)
        {
            var res = new List<List<Building>>();
            var left = new List<Building>(l);
            while (left.Count > 0)
            {
                var g = new List<Building> { left[0] };
                left.RemoveAt(0);
                for (int i = 0; i < g.Count; i++)
                {
                    var (w, h) = cfg.BuildingSize(g[i].type);
                    for (int j = left.Count - 1; j >= 0; j--)
                    {
                        var o = left[j];
                        var (ow, oh) = cfg.BuildingSize(o.type);
                        if (o.row < g[i].row + h + GroupGap && o.row + oh + GroupGap > g[i].row && o.col < g[i].col + w + GroupGap && o.col + ow + GroupGap > g[i].col)
                        { g.Add(o); left.RemoveAt(j); }
                    }
                }
                res.Add(g);
            }
            return res;
        }

        /// <summary>The building leaves its Island: links to it go, its Spirit Bridge pair is cleared on both ends.</summary>
        static void Unhook(GameState s, string area, Building b)
        {
            var a = s.Area(area);
            foreach (var x in a.buildings) x.links?.RemoveAll(l => l.from == b.id || l.to == b.id);
            if (b.pairIsland == null) return;
            var o = s.Area(b.pairIsland)?.BuildingById(b.pairId);
            if (o != null) { o.pairIsland = null; o.pairId = 0; o.pairSends = false; }
            b.pairIsland = null; b.pairId = 0; b.pairSends = false;
        }

        // ---------------------------------------------------------------- placement (same rules as World.PlaceReason)

        sealed class Map
        {
            readonly GameConfig _cfg;
            readonly RegionDef _reg;
            readonly int _n;
            readonly bool[] _occ, _rack;

            public Map(GameConfig cfg, string key) { _cfg = cfg; _reg = cfg.Region(key); _n = cfg.grid.cells; _occ = new bool[_n * _n]; _rack = new bool[_n * _n]; }

            public void Block(int r0, int c0, int w, int h) => Fill(_occ, r0, c0, w, h);

            void Fill(bool[] g, int r0, int c0, int w, int h)
            {
                for (int r = Math.Max(0, r0); r < Math.Min(_n, r0 + h); r++) for (int c = Math.Max(0, c0); c < Math.Min(_n, c0 + w); c++) g[r * _n + c] = true;
            }

            public void Put(string type, int r, int c)
            {
                var (w, h) = _cfg.BuildingSize(type);
                Fill(_occ, r, c, w, h);
                if (_cfg.Building(type).fuel) Fill(_rack, r, c - 3, 3, 2);
            }

            bool In(string zone, int r, int c) { foreach (var z in _cfg.ZoneRects(zone)) if (z.Contains(r, c)) return true; return false; }
            bool Wild(int r, int c) { foreach (var z in _reg.noBuild) if (In(z, r, c)) return true; return false; }

            public bool Fits(string type, int row, int col)
            {
                var d = _cfg.Building(type);
                var (w, h) = _cfg.BuildingSize(type);
                if (row < 0 || col < 0 || row + h > _n || col + w > _n) return false;
                if (d.waterOnly && string.IsNullOrEmpty(_reg.waterZone)) return false;
                if (!string.IsNullOrEmpty(d.onlyArea) && d.onlyArea != _reg.key) return false;
                for (int r = row; r < row + h; r++)
                    for (int c = col; c < col + w; c++)
                    {
                        if (_occ[r * _n + c] || _rack[r * _n + c]) return false;
                        if (d.waterOnly ? !In(_reg.waterZone, r, c) : !d.anyZone && Wild(r, c)) return false;
                    }
                if (!d.fuel) return true;
                if (col < 3) return false;
                for (int r = row; r <= row + 1; r++)
                    for (int c = col - 3; c < col; c++)
                        if (_occ[r * _n + c] || _rack[r * _n + c] || !d.anyZone && Wild(r, c)) return false;
                return true;
            }

            /// <summary>Nearest legal spot to (row, col), ring by ring (the wish is first clamped onto the grid).</summary>
            public bool Nearest(string type, int row, int col, out int nr, out int nc)
            {
                var (w, h) = _cfg.BuildingSize(type);
                row = Math.Max(0, Math.Min(_n - h, row)); col = Math.Max(0, Math.Min(_n - w, col));
                for (int d = 0; d < _n; d++)
                    for (int r = row - d; r <= row + d; r++)
                        for (int c = col - d; c <= col + d; c++)
                            if (Math.Max(Math.Abs(r - row), Math.Abs(c - col)) == d && Fits(type, r, c)) { nr = r; nc = c; return true; }
                nr = row; nc = col;
                return false;
            }

            /// <summary>The point itself, or the middle of the nearest cell no building covers.</summary>
            public (double x, double y) OpenPx(double x, double y)
            {
                double cell = _cfg.grid.cell;
                int r0 = Math.Max(0, Math.Min(_n - 1, (int)(y / cell))), c0 = Math.Max(0, Math.Min(_n - 1, (int)(x / cell)));
                if (!_occ[r0 * _n + c0]) return (x, y);
                for (int d = 1; d < _n; d++)
                    for (int r = Math.Max(0, r0 - d); r <= Math.Min(_n - 1, r0 + d); r++)
                        for (int c = Math.Max(0, c0 - d); c <= Math.Min(_n - 1, c0 + d); c++)
                            if (Math.Max(Math.Abs(r - r0), Math.Abs(c - c0)) == d && !_occ[r * _n + c]) return ((c + 0.5) * cell, (r + 0.5) * cell);
                return (x, y);
            }
        }
    }
}
