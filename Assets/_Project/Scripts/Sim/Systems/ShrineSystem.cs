using System;

namespace IdleGrounds.Sim
{
    /// <summary>
    /// The Sky-Bridge Shrine (ADR 0007 §1): a fixed, indestructible 5×5 building on the Center's north edge. It holds
    /// the Tribute of the NEXT Island in the fixed SHRINE.order; right-click feeding pays it item by item
    /// (<see cref="HandSystem.FeedNeeds"/>, installments kept in <c>world.unlockPaid</c>). A full Tribute opens the
    /// Island and raises its Sky Path (visual only; the Game layer draws it from <see cref="PathFrom"/> on
    /// <see cref="SimEvents.RegionUnlocked"/>). Islands opened out of order by an old save stay open; the Shrine
    /// always offers the first still-locked Island.
    /// </summary>
    public sealed class ShrineSystem
    {
        readonly SimContext _ctx;
        public ShrineSystem(SimContext ctx) { _ctx = ctx; }

        GameConfig Cfg => _ctx.Config;
        GameState S => _ctx.State;
        ShrineDef Def => Cfg.balance.shrine;

        /// <summary>Building type of the Shrine ("sky_shrine").</summary>
        public string BuildingType => Def.building;
        /// <summary>The Island the Shrine stands on ("center").</summary>
        public string Area => Def.area;

        /// <summary>The Island whose Tribute the Shrine takes now: the first still-locked one in SHRINE.order (null = all open).</summary>
        public string NextIsland()
        {
            var order = Cfg.ShrineOrder;
            for (int i = 0; i < order.Count; i++) if (!S.world.IsUnlocked(order[i])) return order[i];
            return null;
        }

        /// <summary>Where k's Sky Path starts: an earlier Island key, <see cref="ShrineDef.PathFromShrine"/>, or null (no Tribute).</summary>
        public string PathFrom(string k) => Cfg.Region(k)?.pathFrom;

        /// <summary>1-based place of k in the order (0 = none).</summary>
        public int OrderOf(string k) => Cfg.Region(k)?.tributeOrder ?? 0;

        /// <summary>The Shrine building (null before the Center's first boot).</summary>
        public Building Building()
        {
            var a = S.Area(Def.area);
            if (a == null) return null;
            foreach (var b in a.buildings) if (b.type == Def.building) return b;
            return null;
        }

        /// <summary>True for the Shrine building (by type).</summary>
        public bool IsShrine(Building b) => b != null && b.type == Def.building;

        // ---------------------------------------------------------------- placement

        /// <summary>
        /// Boot (Simulation.InitAllAreas, after initArea + the starter network; idempotent): the Shrine stands at its anchor. An older save without it gets it inserted:
        /// loose (non-fixed) nodes on the footprint are removed (spawners refill elsewhere) and player buildings on it are
        /// nudged to the nearest free cells (ADR 0007 consequences: save migration).
        /// </summary>
        public void EnsurePlaced(string areaKey)
        {
            if (areaKey != Def.area || Cfg.Building(Def.building) == null) return;
            var area = S.Area(areaKey);
            if (area == null || Building() != null) return;
            var (w, h) = Cfg.BuildingSize(Def.building);
            int r0 = Def.row, c0 = Def.col;
            bool Over(int r, int c, int hh, int ww) => r < r0 + h && r + hh > r0 && c < c0 + w && c + ww > c0;

            area.nodes.RemoveAll(n => !n.isFixed && Over(n.row, n.col, Math.Max(1, n.size), Math.Max(1, n.size)));
            var moved = area.buildings.FindAll(b => Over(b.row, b.col, Cfg.BuildingSize(b.type).h, Cfg.BuildingSize(b.type).w));
            foreach (var b in moved) area.buildings.Remove(b);
            area.buildings.Add(new Building { id = area.nextBuildId++, type = Def.building, row = r0, col = c0, built = true });
            _ctx.Occupancy.Invalidate();
            foreach (var b in moved)
            {
                if (NearestFree(areaKey, b.type, b.row, b.col, out int nr, out int nc)) { b.row = nr; b.col = nc; }
                area.buildings.Add(b);       // no free spot (never on a real map): it stays put, overlapping
                _ctx.Occupancy.Invalidate();
            }
        }

        /// <summary>Nearest cell (ring search, Chebyshev distance ≤ N) where a building of type can be placed.</summary>
        bool NearestFree(string areaKey, string type, int row, int col, out int nr, out int nc)
        {
            int N = _ctx.N;
            for (int d = 1; d < N; d++)
                for (int r = row - d; r <= row + d; r++)
                    for (int c = col - d; c <= col + d; c++)
                    {
                        if (Math.Max(Math.Abs(r - row), Math.Abs(c - col)) != d) continue;
                        if (_ctx.World.CanPlaceBuilding(areaKey, r, c, type)) { nr = r; nc = c; return true; }
                    }
            nr = row; nc = col;
            return false;
        }

        // ---------------------------------------------------------------- feeding

        /// <summary>
        /// dropFromHand on the built Shrine (right-click): feed one item of the next Island's Tribute (or bring a
        /// needed stack to the front). Always handles the press. A full Tribute opens the Island.
        /// </summary>
        public bool Feed(string areaKey, Building b, out DropResult result)
        {
            result = null;
            string k = NextIsland();
            if (k == null) return true;
            var P = _ctx.Progression;
            var rem = P.UnlockRemaining(k);
            if (rem == null) return true;
            var entry = P.PaidEntry(k, true);
            var res = _ctx.Hand.FeedNeeds(rem, entry.paid);
            if (entry.paid.Count == 0) P.DeletePaid(k);
            if (res != null && res.kind == DropResultKind.Fed)
            {
                _ctx.Flow.Consume(res.item, 1);
                if (P.UnlockRemaining(k).Count == 0) Complete(k);
            }
            result = res;
            return true;
        }

        /// <summary>A full Tribute: installments cleared, the Island opens (RegionUnlocked ⇒ its Sky Path rises), unlock sound.</summary>
        public void Complete(string k)
        {
            _ctx.Progression.DeletePaid(k);
            _ctx.Progression.OpenRegion(k);
            _ctx.Events.RaiseSound("unlock", k);
        }
    }
}
