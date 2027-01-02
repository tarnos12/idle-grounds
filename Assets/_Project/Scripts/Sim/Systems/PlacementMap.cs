using System;

namespace IdleGrounds.Sim
{
    /// <summary>
    /// Free-spot search on one Island with the rules of <see cref="World.PlaceReason"/> (bounds, wild land, water, other buildings,
    /// fuel racks), as a flat cell map: fast enough to scan a whole Island for many buildings. Loose nodes do not block; the
    /// caller clears them. Used by <see cref="GridShrink"/> and <see cref="ParkingSystem"/>.
    /// </summary>
    internal sealed class PlacementMap
    {
        readonly GameConfig _cfg;
        readonly RegionDef _reg;
        readonly int _n;
        readonly bool[] _occ, _rack;

        public PlacementMap(GameConfig cfg, string key) { _cfg = cfg; _reg = cfg.Region(key); _n = cfg.grid.cells; _occ = new bool[_n * _n]; _rack = new bool[_n * _n]; }

        /// <summary>The Island as it stands: every building, fuel rack and fixture.</summary>
        public static PlacementMap Of(GameConfig cfg, AreaState a)
        {
            var m = new PlacementMap(cfg, a.key);
            foreach (var nd in a.nodes) if (nd.isFixed) m.Block(nd.row, nd.col, nd.size, nd.size);
            foreach (var b in a.buildings) if (cfg.Building(b.type) != null) m.Put(b.type, b.row, b.col);
            return m;
        }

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
