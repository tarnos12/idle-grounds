using System;
using System.Collections.Generic;

namespace IdleGrounds.Sim
{
    /// <summary>
    /// Requesters (ADR 0007 §4): one pre-placed, indestructible NPC building per Island, each with 3 requests that are
    /// all open at once. Right-click feeding pays the <b>picked</b> request item by item (<see cref="HandSystem.FeedNeeds"/>;
    /// installments kept per request, so switching cards is free); when the picked card takes nothing from the hand,
    /// the next open card that does is fed and becomes the pick. A finished request applies its reward: buildings
    /// (REVEAL <c>{"request": id}</c>, read by <see cref="BuildingSystem.IsBuildingUnlocked"/>) and/or utility bonus
    /// levels (<see cref="GameState.bonuses"/>, read via <see cref="Bonus"/>). Requests never gate progression.
    /// </summary>
    public sealed class RequesterSystem
    {
        readonly SimContext _ctx;
        public RequesterSystem(SimContext ctx) { _ctx = ctx; }

        GameConfig Cfg => _ctx.Config;
        GameState S => _ctx.State;
        RequestState R => S.requests ??= new RequestState();

        /// <summary>Utility bonus level (0 = none): <c>Requests.Bonus(key)</c> of ADR 0007.</summary>
        public int Bonus(string key) => S.Bonus(key);

        // ---------------------------------------------------------------- queries

        /// <summary>The requester whose NPC this building is (null = not an NPC).</summary>
        public RequesterDef Of(Building b) => b != null ? Cfg.RequesterOfType(b.type) : null;
        public bool IsRequester(Building b) => Of(b) != null;

        /// <summary>The NPC building of requester <paramref name="npc"/> on its Island (null before boot placement).</summary>
        public Building NpcBuilding(string npc)
        {
            var d = Cfg.Requester(npc);
            var a = d != null ? S.Area(d.area) : null;
            if (a == null) return null;
            foreach (var b in a.buildings) if (b.type == d.building) return b;
            return null;
        }

        public bool IsDone(string id) => id != null && R.done.Contains(id);

        /// <summary>Requests finished so far (all requesters).</summary>
        public int DoneCount() { int n = 0; foreach (var id in R.done) if (Cfg.Request(id) != null) n++; return n; }

        /// <summary>Unfinished requests of <paramref name="npc"/>.</summary>
        public int OpenCount(string npc)
        {
            var d = Cfg.Requester(npc);
            if (d == null) return 0;
            int n = 0;
            foreach (var q in d.requests) if (!IsDone(q.id)) n++;
            return n;
        }

        /// <summary>Unfinished requests of <paramref name="npc"/> that can be finished now (no wait); the NPC's marker shows while &gt; 0. No allocation.</summary>
        public int ReadyCount(string npc)
        {
            var d = Cfg.Requester(npc);
            if (d == null || !S.world.IsUnlocked(d.area)) return 0;     // an NPC on a locked Island waits for its Island
            int n = 0;
            foreach (var q in d.requests) if (!IsDone(q.id) && !IsWaiting(q)) n++;
            return n;
        }

        /// <summary>True while a "waits" item of <paramref name="q"/> is still out of reach (see <see cref="WaitReason"/>).</summary>
        public bool IsWaiting(RequestDef q)
        {
            if (q == null) return false;
            foreach (var w in q.waits)
            {
                if (w.until != null && w.until.StartsWith("stage:"))
                {
                    if (S.dragon.stage < (int.TryParse(w.until.Substring(6), out int v) ? v : 0)) return true;
                }
                else if (w.until != null && w.until.StartsWith(RequestWait.RequestPrefix))
                {
                    if (!IsDone(w.until.Substring(RequestWait.RequestPrefix.Length))) return true;
                }
                else if (!S.world.IsUnlocked(w.until)) return true;
            }
            return false;
        }

        RequestPaid PaidEntry(string id, bool create)
        {
            foreach (var e in R.paid) if (e.id == id) return e;
            if (!create) return null;
            var p = new RequestPaid { id = id };
            R.paid.Add(p);
            return p;
        }

        /// <summary>Installments paid toward request <paramref name="id"/> (a copy; empty when none).</summary>
        public ItemCounts Paid(string id) => PaidEntry(id, false)?.paid.Clone() ?? new ItemCounts();
        /// <summary>Non-allocating <see cref="Paid(string)"/>.</summary>
        public void Paid(string id, ItemCounts into) => into.CopyFromReuse(PaidEntry(id, false)?.paid);

        /// <summary>What request <paramref name="id"/> still needs (empty when done or unknown).</summary>
        public ItemCounts Remaining(string id)
        {
            var rem = new ItemCounts();
            Remaining(id, rem);
            return rem;
        }

        /// <summary>Non-allocating <see cref="Remaining(string)"/>.</summary>
        public void Remaining(string id, ItemCounts into)
        {
            into.ClearReuse();
            var q = Cfg.Request(id);
            if (q == null || IsDone(id)) return;
            var paid = PaidEntry(id, false)?.paid;
            foreach (var n in q.needs)
            {
                int r = NeedQty(n) - (paid?.Get(n.item) ?? 0);
                if (r > 0) into.Set(n.item, r);
            }
        }

        /// <summary>One need line's quantity (TEST cost scaling applies, like Tributes).</summary>
        int NeedQty(ItemQty n) => Math.Max(1, _ctx.Timing.Scaled(n.qty));

        /// <summary>The full needs of request <paramref name="id"/> (data order) into a caller-owned map (cleared with reuse).</summary>
        public void Needs(string id, ItemCounts into)
        {
            into.ClearReuse();
            var q = Cfg.Request(id);
            if (q == null) return;
            foreach (var n in q.needs) into.Set(n.item, NeedQty(n));
        }

        /// <summary>
        /// Why request <paramref name="id"/> cannot be finished yet (a "†" item whose Island is still locked, or a Dragon
        /// stage not reached), or null. Player-facing.
        /// </summary>
        public string WaitReason(string id)
        {
            var q = Cfg.Request(id);
            if (q == null || IsDone(id)) return null;
            foreach (var w in q.waits)
            {
                string item = Cfg.Item(w.item)?.name ?? w.item;
                if (w.until != null && w.until.StartsWith("stage:"))
                {
                    int st = int.TryParse(w.until.Substring(6), out int v) ? v : 0;
                    if (S.dragon.stage < st) return item + " comes after the Dragon's stage " + st;
                }
                else if (w.until != null && w.until.StartsWith(RequestWait.RequestPrefix))
                {
                    var need = Cfg.Request(w.until.Substring(RequestWait.RequestPrefix.Length));
                    if (need != null && !IsDone(need.id)) return item + " needs the " + (need.name ?? need.id) + " first";
                }
                else if (!S.world.IsUnlocked(w.until))
                    return item + " comes from " + (Cfg.Region(w.until)?.name ?? w.until);
            }
            return null;
        }

        /// <summary>The card right-click feeding goes to first: the picked one if still open, else the first open one (null = all done).</summary>
        public string Picked(string npc)
        {
            var d = Cfg.Requester(npc);
            if (d == null) return null;
            foreach (var p in R.picked)
                if (p.npc == npc && Cfg.Request(p.id) != null && !IsDone(p.id) && Cfg.RequestOwner(p.id) == d) return p.id;
            foreach (var q in d.requests) if (!IsDone(q.id)) return q.id;
            return null;
        }

        /// <summary>Pick request <paramref name="id"/> (Request panel card click). False for unknown / finished requests.</summary>
        public bool Pick(string id)
        {
            var owner = Cfg.RequestOwner(id);
            if (owner == null || IsDone(id)) return false;
            foreach (var p in R.picked) if (p.npc == owner.id) { p.id = id; return true; }
            R.picked.Add(new RequestPick { npc = owner.id, id = id });
            return true;
        }

        // ---------------------------------------------------------------- placement

        /// <summary>
        /// Boot (Simulation.InitAllAreas, after the Shrine; idempotent): every requester's NPC stands on its Island — at its
        /// anchor, or the nearest spot that is in bounds, buildable land and free of buildings and fixtures (loose nodes
        /// under it are cleared; their spawners refill elsewhere). Older saves get their NPCs the same way.
        /// </summary>
        public void EnsurePlaced()
        {
            foreach (var d in Cfg.Requesters)
            {
                var area = S.Area(d.area);
                if (area == null || Cfg.Building(d.building) == null || NpcBuilding(d.id) != null) continue;
                if (!FindSpot(d.area, d.building, d.row, d.col, out int r0, out int c0)) continue;
                var (w, h) = Cfg.BuildingSize(d.building);
                area.nodes.RemoveAll(n => !n.isFixed && n.row < r0 + h && n.row + Math.Max(1, n.size) > r0 && n.col < c0 + w && n.col + Math.Max(1, n.size) > c0);
                area.buildings.Add(new Building { id = area.nextBuildId++, type = d.building, row = r0, col = c0, built = true });
                _ctx.Occupancy.Invalidate();
            }
        }

        /// <summary>Nearest spot (ring search from the anchor, Chebyshev distance) for the NPC: loose nodes do not block.</summary>
        bool FindSpot(string areaKey, string type, int row, int col, out int nr, out int nc)
        {
            int N = _ctx.N;
            for (int d = 0; d < N; d++)
                for (int r = row - d; r <= row + d; r++)
                    for (int c = col - d; c <= col + d; c++)
                    {
                        if (Math.Max(Math.Abs(r - row), Math.Abs(c - col)) != d) continue;
                        if (SpotFree(areaKey, type, r, c)) { nr = r; nc = c; return true; }
                    }
            nr = row; nc = col;
            return false;
        }

        bool SpotFree(string areaKey, string type, int row, int col)
        {
            var (w, h) = Cfg.BuildingSize(type);
            int N = _ctx.N;
            if (row < 1 || col < 1 || row + h > N - 1 || col + w > N - 1) return false;
            var area = S.Area(areaKey);
            var W = _ctx.World;
            for (int r = row; r < row + h; r++)
                for (int c = col; c < col + w; c++)
                {
                    if (W.InNoBuild(areaKey, r, c) || W.InWater(areaKey, r, c)) return false;
                    if (W.BuildingAt(areaKey, r, c) != null) return false;
                }
            // keep one cell clear around it (no building or fixture hugging the NPC)
            foreach (var b in area.buildings)
            {
                var (bw, bh) = Cfg.BuildingSize(b.type);
                if (b.row < row + h + 1 && b.row + bh > row - 1 && b.col < col + w + 1 && b.col + bw > col - 1) return false;
            }
            foreach (var n in area.nodes)
            {
                if (!n.isFixed) continue;     // loose nodes and decoration under the footprint are cleared
                int s = Math.Max(1, n.size);
                if (n.row < row + h + 1 && n.row + s > row - 1 && n.col < col + w + 1 && n.col + s > col - 1) return false;
            }
            return true;
        }

        // ---------------------------------------------------------------- feeding

        /// <summary>
        /// dropFromHand on a requester NPC (right-click): feed one item to the picked request, else to the first open
        /// request that takes something in the hand (it becomes the pick). Always handles the press.
        /// </summary>
        public bool Feed(string areaKey, Building b, out DropResult result)
        {
            result = null;
            var d = Of(b);
            if (d == null) return true;
            string first = Picked(d.id);
            if (first == null) return true;
            result = FeedOne(first);
            if (result != null) return true;
            foreach (var q in d.requests)
            {
                if (q.id == first || IsDone(q.id)) continue;
                var res = FeedOne(q.id);
                if (res == null) continue;
                Pick(q.id);
                result = res;
                return true;
            }
            return true;
        }

        readonly ItemCounts _rem = new ItemCounts();

        DropResult FeedOne(string id)
        {
            Remaining(id, _rem);
            if (_rem.Count == 0) return null;
            var entry = PaidEntry(id, true);
            var res = _ctx.Hand.FeedNeeds(_rem, entry.paid);
            if (entry.paid.Count == 0) R.paid.Remove(entry);
            if (res != null && res.kind == DropResultKind.Fed)
            {
                _ctx.Flow.Consume(res.item, 1);
                Remaining(id, _rem);
                if (_rem.Count == 0) Complete(id);
            }
            return res;
        }

        /// <summary>Finish request <paramref name="id"/>: installments cleared, marked done, reward applied, event + sound.</summary>
        public void Complete(string id)
        {
            var q = Cfg.Request(id);
            var owner = Cfg.RequestOwner(id);
            if (q == null || IsDone(id)) return;
            R.paid.RemoveAll(e => e.id == id);
            R.done.Add(id);
            ApplyReward(q);
            _ctx.Events.RaiseRequestFulfilled(owner?.id, id);
            _ctx.Events.RaiseSound("unlock", owner?.area);
        }

        /// <summary>Bonus levels: never lower an owned level (a migrated perk may already be higher).</summary>
        void ApplyReward(RequestDef q)
        {
            S.bonuses ??= new ItemCounts();
            foreach (var bo in q.reward.bonus)
                if (bo.qty > S.bonuses.Get(bo.item)) S.bonuses.Set(bo.item, bo.qty);
        }

        // ---------------------------------------------------------------- save migration (schema 4)

        /// <summary>
        /// Retired perks (ADR 0007 §4 "(ex …)") whose successor request exists in this config: an owned perk marks the
        /// request done ("gifted") — its bonus is already carried by the migrated <see cref="GameState.bonuses"/>.
        /// </summary>
        public static readonly (string perk, string request)[] PerkSuccessors =
        {
            ("hands", "lin_stores"), ("autoboost", "kang_auto"), ("bounty", "tian_fields"), ("regrow", "tian_fields"),
            ("hall", "qingyun_hall"), ("ember", "ouyang_fuel"),
            // Phase 4 Islands (inert until those requests exist)
            ("slumber", "lei_wisps"), ("gale", "lei_wisps"), ("haste", "lei_haste"), ("fury", "yao_fury"), ("bless", "mo_bless"),
        };

        /// <summary>Gift the successor request of every owned legacy perk (idempotent; bonuses only raised, never lowered).</summary>
        public static void GiftLegacyPerks(GameState s, GameConfig cfg)
        {
            s.requests ??= new RequestState();
            if (s.legacyPerks == null) return;
            foreach (var (perk, req) in PerkSuccessors)
            {
                if (s.legacyPerks.Get(perk) <= 0) continue;
                var q = cfg.Request(req);
                if (q == null || s.requests.done.Contains(req)) continue;
                s.requests.done.Add(req);
                if (!s.requests.gifted.Contains(req)) s.requests.gifted.Add(req);
                s.requests.paid.RemoveAll(e => e.id == req);
                s.bonuses ??= new ItemCounts();
                foreach (var bo in q.reward.bonus)
                    if (bo.qty > s.bonuses.Get(bo.item)) s.bonuses.Set(bo.item, bo.qty);
            }
        }
    }
}
