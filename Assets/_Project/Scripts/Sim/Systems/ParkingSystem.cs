using System;
using System.Collections.Generic;

namespace IdleGrounds.Sim
{
    /// <summary>
    /// ADR 0008: buildings that had no room when the Islands shrank wait in <see cref="GameState.parked"/> with everything in them.
    /// <see cref="Retry"/> puts them back: their own Island first, then any other open one. It runs at boot, and on the one Island
    /// where room appeared after an unlock or a demolition. They come back built as they were, without lantern links.
    /// </summary>
    public sealed class ParkingSystem
    {
        readonly SimContext _ctx;
        public ParkingSystem(SimContext ctx) { _ctx = ctx; }

        GameConfig Cfg => _ctx.Config;
        GameState S => _ctx.State;

        public int Count => S.parked?.Count ?? 0;

        /// <summary>Places what fits (only on <paramref name="onlyArea"/> when given); returns how many.</summary>
        public int Retry(string onlyArea = null)
        {
            if (Count == 0) return 0;
            var maps = new Dictionary<string, PlacementMap>();
            var full = new HashSet<(string area, string type)>();   // room only shrinks during one pass
            var left = new List<ParkedBuilding>();
            int placed = 0;
            string lastArea = null; Building last = null;
            foreach (var p in S.parked)
            {
                var to = Spot(p, onlyArea, maps, full, out int r, out int c);
                if (to == null) { left.Add(p); continue; }
                Put(to, p.building, r, c);
                maps[to.key].Put(p.building.type, r, c);
                placed++; lastArea = to.key; last = p.building;
            }
            if (placed == 0) return 0;
            S.parked = left;
            _ctx.Occupancy.Invalidate();
            _ctx.Events.RaiseParkedPlaced(placed, lastArea, last);
            return placed;
        }

        AreaState Spot(ParkedBuilding p, string onlyArea, Dictionary<string, PlacementMap> maps, HashSet<(string, string)> full, out int r, out int c)
        {
            r = c = 0;
            var b = p.building;
            if (Cfg.Building(b.type).ending && EndingStands()) return null;
            for (int i = -1; i < S.areas.Count; i++)
            {
                var a = i < 0 ? S.Area(p.area) : S.areas[i];
                if (a == null || i >= 0 && a.key == p.area || onlyArea != null && a.key != onlyArea || !S.world.IsUnlocked(a.key) || full.Contains((a.key, b.type))) continue;
                if (!maps.TryGetValue(a.key, out var m)) maps[a.key] = m = PlacementMap.Of(Cfg, a);
                if (i < 0 ? m.Nearest(b.type, b.row, b.col, out r, out c) : m.Nearest(b.type, _ctx.N - 8, _ctx.N / 2, out r, out c)) return a;
                full.Add((a.key, b.type));
            }
            return null;
        }

        bool EndingStands()
        {
            foreach (var a in S.areas) foreach (var b in a.buildings) if (Cfg.Building(b.type)?.ending == true) return true;
            return false;
        }

        void Put(AreaState a, Building b, int row, int col)
        {
            var (w, h) = Cfg.BuildingSize(b.type);
            // bushes and the like give way: what was already knocked off them drops, a new one grows elsewhere
            foreach (var n in a.nodes.FindAll(n => !n.isFixed && n.row < row + h && n.row + Math.Max(1, n.size) > row && n.col < col + w && n.col + Math.Max(1, n.size) > col))
            {
                if (n.pending != null)
                {
                    var (x, y) = _ctx.World.NodeCenterPx(n);
                    foreach (var e in n.pending) for (int i = 0; i < e.qty; i++) a.ground.Add(new GroundItem { id = a.nextGroundId++, item = e.item, x = x, y = y });
                }
                if (n.spawnerKind != null) _ctx.Nodes.DepleteNode(a.key, n); else a.nodes.Remove(n);
            }
            b.id = a.nextBuildId++;
            b.row = row; b.col = col;
            b.links?.Clear();
            _ctx.Buildings.InitLogistics(b);
            a.buildings.Add(b);
        }

        // ---------------------------------------------------------------- what the player is told

        /// <summary>After loading a save from the larger grid (null = nothing moved).</summary>
        public string MovedNotice()
        {
            var m = S.gridMove;
            if (m == null) return null;
            if (m.otherIsland == 0) return "Your Islands are smaller now. Everything you own moved along.";
            return "Your Islands are smaller now. " + (m.otherIsland == 1 ? "1 building" : m.otherIsland + " buildings") + " moved to another Island and lost " + (m.otherIsland == 1 ? "its" : "their") + " links.";
        }

        /// <summary>While buildings wait (null = none).</summary>
        public string WaitingNotice()
        {
            if (Count == 0) return null;
            return (Count == 1 ? "1 building waits" : Count + " buildings wait") + " for a free place. Demolish something or open an Island.";
        }

        /// <summary>After <see cref="SimEvents.ParkedPlaced"/>.</summary>
        public string PlacedNotice(int placed, string area, Building b)
        {
            string s = placed == 1
                ? (Cfg.Building(b.type)?.name ?? b.type) + " is back, on " + (Cfg.Region(area)?.name ?? area) + "."
                : placed + " buildings are back on your Islands.";
            return Count == 0 ? s : s + " " + Count + " still wait" + (Count == 1 ? "s." : ".");
        }
    }
}
