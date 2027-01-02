using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;

namespace IdleGrounds.Sim
{
    /// <summary>
    /// Save format (engine-systems §1.4-1.5, ADR 0001 "Saves"): the GameState
    /// object graph as JSON, written/read by reflection over the public,
    /// non-[NonSerialized] instance fields (so transients never persist and
    /// new fields need no codec change). Pure C# — no Newtonsoft, testable
    /// without Unity.
    ///
    /// Shape notes: field names = C# field names (≈ the JS GS keys);
    /// <see cref="ItemCounts"/> is a JSON object {item: qty} in insertion
    /// order; enums are strings; NaN doubles are null (lastSeen /
    /// offlineAwayFrom null = "none" — both are legacy, read but unused since
    /// ADR 0002). `schemaVersion` is stamped on every save; a save from a
    /// newer schema is refused. Spirit Bridge pairs (Building.pairIsland /
    /// pairId / pairSends) and sky wisps (GameState.skyWisps) round-trip like
    /// every other field.
    ///
    /// Load = merge onto <see cref="GameState.CreateInitial"/> (missing fields
    /// keep their defaults) + the schema migrations (<see cref="MigrateFromV1"/>:
    /// ascension removed, ADR 0007; <see cref="GridShrink"/>: smaller Islands, ADR 0008) + the §1.5 sanitisation rules on EVERY load
    /// (unknown ids scrubbed, clamps, defaults). Idempotent:
    /// load(save(load(x))) == load(x). Legacy web-save migrations
    /// (quest-chain remap, starter inference, scalar fuel/queue formats) are
    /// not ported — C# saves never contain them.
    /// </summary>
    public static class SaveCodec
    {
        /// <summary>Nesting deeper than this is rejected before parsing (MiniJson recurses).</summary>
        public const int MaxDepth = 64;

        // ================================================================
        // serialize
        // ================================================================

        /// <summary>
        /// `saveState()`: the state as JSON. <paramref name="lastSeenStamp"/> is
        /// written as lastSeen (informational only — no offline progress, ADR
        /// 0002); null keeps state.lastSeen. `build` is always written closed.
        /// The state itself is not modified.
        /// </summary>
        public static string Serialize(GameState s, double? lastSeenStamp = null)
        {
            if (s == null) throw new ArgumentNullException(nameof(s));
            var w = new JsonWriter(64 * 1024);
            w.BeginObject();
            foreach (var f in Fields(typeof(GameState)))
            {
                w.Key(f.Name);
                switch (f.Name)
                {
                    case "schemaVersion": w.Value(GameState.SchemaVersion); break;
                    case "build": w.BeginObject().Key("open").Value(false).Key("placing").Null().EndObject(); break;
                    case "lastSeen": w.Value(lastSeenStamp ?? s.lastSeen); break;
                    default: WriteValue(w, f.GetValue(s), f.FieldType); break;
                }
            }
            w.EndObject();
            return w.ToString();
        }

        static void WriteValue(JsonWriter w, object v, Type t)
        {
            if (v == null) { w.Null(); return; }
            if (t == typeof(int)) { w.Value((int)v); return; }
            if (t == typeof(long)) { w.Value((long)v); return; }
            if (t == typeof(double)) { w.Value((double)v); return; }
            if (t == typeof(float)) { w.Value((double)(float)v); return; }
            if (t == typeof(bool)) { w.Value((bool)v); return; }
            if (t == typeof(string)) { w.Value((string)v); return; }
            if (t.IsEnum) { w.Value(v.ToString()); return; }
            if (t == typeof(ItemCounts))
            {
                w.BeginObject();
                foreach (var e in (ItemCounts)v) if (e != null && e.item != null) w.Key(e.item).Value(e.qty);
                w.EndObject();
                return;
            }
            var et = ListElementType(t);
            if (et != null)
            {
                w.BeginArray();
                foreach (var x in (IList)v) WriteValue(w, x, et);
                w.EndArray();
                return;
            }
            w.BeginObject();
            foreach (var f in Fields(t)) { w.Key(f.Name); WriteValue(w, f.GetValue(v), f.FieldType); }
            w.EndObject();
        }

        // ================================================================
        // deserialize
        // ================================================================

        /// <summary>`loadState()` — the sanitised state, or null on any failure (never throws).</summary>
        public static GameState Deserialize(string json, GameConfig cfg, double now) =>
            TryDeserialize(json, cfg, now, out var s, out _) ? s : null;

        /// <summary>
        /// Parse + merge onto a fresh state + sanitise. False (state null,
        /// reason set) when the text is empty, not JSON, too deep, not a C#
        /// save (missing `areas` array / `world` object), from a newer schema,
        /// or anything throws. Never throws.
        /// </summary>
        public static bool TryDeserialize(string json, GameConfig cfg, double now, out GameState state, out string reason)
        {
            state = null;
            reason = null;
            try
            {
                if (cfg == null) { reason = "no config"; return false; }
                if (string.IsNullOrWhiteSpace(json)) { reason = "empty save"; return false; }
                if (!DepthOk(json, MaxDepth)) { reason = "nesting too deep"; return false; }
                object root;
                try { root = MiniJson.Parse(json); }
                catch (Exception e) { reason = "unparsable: " + e.Message; return false; }
                if (!(root is JsonObject o)) { reason = "root is not an object"; return false; }
                if (!(o.Get("areas") is List<object>)) { reason = "missing areas"; return false; }
                if (!(o.Get("world") is JsonObject)) { reason = "missing world"; return false; }
                if (o.Get("schemaVersion") is double sv && sv > GameState.SchemaVersion)
                { reason = "save is from a newer version (schema " + sv + ")"; return false; }

                cfg.Build();
                var fresh = GameState.CreateInitial(cfg, (long)now);
                // the generic merge overwrites these lists wholesale: keep the fresh defaults to merge by key
                var freshUnlocked = new List<RegionFlag>(fresh.world.unlocked);
                int savedSchema = o.Get("schemaVersion") is double sv0 ? (int)sv0 : 1;
                int savedGrid = SavedGrid(o, savedSchema, cfg);
                Populate(fresh, o);
                if (savedSchema < 2) MigrateFromV1(fresh, o, cfg, savedGrid);      // works with the saved cells
                // ADR 0008: everything onto today's grid, before the steps below drop refunds at today's anchors
                fresh.gridMove = savedGrid > cfg.grid.cells ? GridShrink.Apply(fresh, cfg, savedGrid) : null;
                if (savedSchema < 3) MigrateToV3(fresh, cfg);
                if (savedSchema < 4) MigrateToV4(fresh, cfg);
                if (savedSchema < 5) MigrateToV5(fresh, cfg);
                // lastSeen / offlineAwayFrom: absent or null ⇒ null (NaN). Legacy, unused (ADR 0002).
                fresh.lastSeen = o.Get("lastSeen") is double ls ? ls : double.NaN;
                fresh.offlineAwayFrom = o.Get("offlineAwayFrom") is double af ? af : double.NaN;
                Sanitize(fresh, cfg, now, freshUnlocked, savedGrid);
                state = fresh;
                return true;
            }
            catch (Exception e)
            {
                state = null;
                reason = "load failed: " + e.GetType().Name + ": " + e.Message;
                return false;
            }
        }

        /// <summary>The only grid size shipped before schema 6.</summary>
        public const int LegacyGridCells = 93;

        /// <summary>
        /// The grid a save was made on. A missing or nonsense stamp: the old 93 cells before schema 6, else today's grid
        /// (a building that then stands outside it is parked by the sanitiser, not lost).
        /// </summary>
        static int SavedGrid(JsonObject o, int schema, GameConfig cfg)
        {
            if (o.Get("gridCells") is double g && g >= 8 && g <= 1024) return (int)g;
            return schema < 6 ? LegacyGridCells : cfg.grid.cells;
        }

        /// <summary>schemaVersion of a save text without loading it (1 = no stamp, 0 = not a readable save).</summary>
        public static int PeekSchema(string json)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(json) || !DepthOk(json, MaxDepth) || !(MiniJson.Parse(json) is JsonObject o)) return 0;
                return o.Get("schemaVersion") is double v ? (int)v : 1;
            }
            catch (Exception) { return 0; }
        }

        /// <summary>Max bracket depth outside strings ≤ limit (guards MiniJson's recursion).</summary>
        static bool DepthOk(string s, int limit)
        {
            int d = 0;
            bool inStr = false;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (inStr)
                {
                    if (c == '\\') i++;
                    else if (c == '"') inStr = false;
                    continue;
                }
                if (c == '"') inStr = true;
                else if (c == '{' || c == '[') { if (++d > limit) return false; }
                else if (c == '}' || c == ']') d--;
            }
            return true;
        }

        /// <summary>Overlay every present key of <paramref name="src"/> onto <paramref name="target"/>'s fields.</summary>
        static void Populate(object target, JsonObject src)
        {
            foreach (var f in Fields(target.GetType()))
            {
                if (!src.Has(f.Name)) continue;
                var cur = f.GetValue(target);
                if (Convert(f.FieldType, src.Get(f.Name), cur, out var v)) f.SetValue(target, v);
            }
        }

        /// <summary>
        /// JSON value → field value. False = keep the field's current value
        /// (wrong type, or null for a field whose default is non-null).
        /// Doubles: null / non-number ⇒ NaN (sanitised later).
        /// </summary>
        static bool Convert(Type t, object j, object cur, out object v)
        {
            v = null;
            if (t == typeof(double))
            {
                v = j is double d ? d : double.NaN;
                return true;
            }
            if (t == typeof(float)) { v = j is double fd ? (float)fd : float.NaN; return true; }
            if (t == typeof(int))
            {
                if (!(j is double d) || double.IsNaN(d)) return false;
                v = (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, Math.Floor(d)));
                return true;
            }
            if (t == typeof(long))
            {
                if (!(j is double d) || double.IsNaN(d)) return false;
                v = (long)Math.Max(-9e15, Math.Min(9e15, Math.Floor(d)));
                return true;
            }
            if (t == typeof(bool))
            {
                if (j is bool b) { v = b; return true; }
                if (j is double bd) { v = bd != 0; return true; }
                return false;
            }
            if (t == typeof(string))
            {
                if (j == null || j is string) { v = j; return true; }
                return false;
            }
            if (t.IsEnum)
            {
                if (j is string es)
                {
                    try { v = Enum.Parse(t, es, true); return true; }
                    catch (ArgumentException) { return false; }
                }
                if (j is double ed && Enum.IsDefined(t, (int)ed)) { v = Enum.ToObject(t, (int)ed); return true; }
                return false;
            }
            // reference types: null ⇒ null only where the default is null
            if (j == null) { v = null; return cur == null; }
            if (t == typeof(ItemCounts))
            {
                if (!(j is JsonObject jo)) return false;
                var ic = new ItemCounts();
                foreach (var kv in jo.Entries)
                    if (kv.Value is double q && !double.IsNaN(q) && !double.IsInfinity(q))
                        ic.Set(kv.Key, (int)Math.Max(int.MinValue, Math.Min(int.MaxValue, Math.Floor(q))));
                v = ic;
                return true;
            }
            var et = ListElementType(t);
            if (et != null)
            {
                if (!(j is List<object> ja)) return false;
                var list = (IList)Activator.CreateInstance(t);
                foreach (var x in ja)
                {
                    if (x == null && !et.IsValueType && et != typeof(string)) continue;   // drop null entries
                    if (Convert(et, x, null, out var ev))
                    {
                        if (ev == null && !et.IsValueType && et != typeof(string)) continue;
                        list.Add(ev);
                    }
                }
                v = list;
                return true;
            }
            if (t.IsClass)
            {
                if (!(j is JsonObject so)) return false;
                var obj = cur ?? Activator.CreateInstance(t);
                Populate(obj, so);
                v = obj;
                return true;
            }
            return false;
        }

        // ================================================================
        // reflection helpers
        // ================================================================

        static readonly Dictionary<Type, FieldInfo[]> _fields = new Dictionary<Type, FieldInfo[]>();

        /// <summary>Persisted fields: public instance, not [NonSerialized], not readonly/const.</summary>
        static FieldInfo[] Fields(Type t)
        {
            lock (_fields)
            {
                if (_fields.TryGetValue(t, out var fs)) return fs;
                var res = new List<FieldInfo>();
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Public))
                    if (!f.IsNotSerialized && !f.IsInitOnly && !f.IsLiteral) res.Add(f);
                fs = res.ToArray();
                _fields[t] = fs;
                return fs;
            }
        }

        static Type ListElementType(Type t) =>
            t.IsGenericType && t.GetGenericTypeDefinition() == typeof(List<>) ? t.GetGenericArguments()[0] : null;

        /// <summary>Every cell of a spawner node lies in its spawner's zone (unknown spawner / empty zone: kept).</summary>
        static bool InSpawnerZone(GameConfig cfg, RegionDef reg, Node n)
        {
            var sp = reg.spawners.Find(x => x.kind == n.spawnerKind);
            var rects = sp != null ? cfg.ZoneRects(sp.zone) : null;
            if (rects == null || rects.Count == 0) return true;
            for (int r = n.row; r < n.row + n.size; r++)
                for (int c = n.col; c < n.col + n.size; c++)
                {
                    bool inside = false;
                    foreach (var z in rects) if (z.Contains(r, c)) { inside = true; break; }
                    if (!inside) return false;
                }
            return true;
        }

        static bool Finite(double d) => !double.IsNaN(d) && !double.IsInfinity(d);

        /// <summary>
        /// Quest ids of earlier QUEST_CHAIN stamps, in chain order. Chain 2 = the original 14-quest tutorial
        /// (before the Island onboarding quests bridge / caravan / wine were inserted; chain 3).
        /// </summary>
        public static readonly Dictionary<int, string[]> LegacyQuestChains = new Dictionary<int, string[]>
        {
            [2] = new[] { "wood", "leaves", "dragon1", "fox", "build", "upgrade", "link", "explore", "dragon2", "iron", "waters", "dragon3", "weaver", "cultivate" },
        };

        /// <summary>
        /// Quest cursor of a non-veteran save stamped with an older, known chain: the same quest by id in the
        /// current chain (a player mid-way keeps their place — quests inserted before it are skipped, never
        /// replayed); a finished old chain stays finished. False = unknown chain / id (caller clamps).
        /// </summary>
        public static bool RemapQuestIdx(int oldChain, int oldIdx, GameConfig cfg, out int idx)
        {
            idx = 0;
            if (!LegacyQuestChains.TryGetValue(oldChain, out var ids)) return false;
            if (oldIdx >= ids.Length) { idx = cfg.quests.Count; return true; }
            if (oldIdx < 0) return false;
            int j = cfg.QuestIndex(ids[oldIdx]);
            if (j < 0) return false;
            idx = j;
            return true;
        }

        // ================================================================
        // schema 1 → 2: ascension removed (ADR 0007, phase 1)
        // ================================================================

        /// <summary>Utility bonus keys (the retired perks that have a requester successor, ADR 0007 §4).</summary>
        public static readonly string[] BonusKeys = { "haste", "hall", "slumber", "hands", "ember", "autoboost", "regrow", "gale", "fury", "bless", "bounty" };
        /// <summary>Sanity cap for a bonus level (the old perks maxed at 5).</summary>
        public const int MaxBonusLevel = 10;
        /// <summary>Type id of the retired Ascension Gate.</summary>
        public const string LegacyGateType = "ascension_gate";
        /// <summary>The retired Ascension Gate's cost (refunded when a built one is removed).</summary>
        public static readonly ItemQty[] LegacyGateCost = { new ItemQty("talisman", 14), new ItemQty("star_steel", 20), new ItemQty("dragon_scale", 6) };
        /// <summary>Retired GATE_OFFERINGS: offering items (count-only saves attribute from the last), 2 per item, 6 total.</summary>
        static readonly string[] LegacyOfferingItems = { "talisman", "star_steel", "dragon_scale" };
        const int LegacyOfferingPerType = 2, LegacyOfferingCap = 6;

        /// <summary>
        /// A pre-ADR-0007 save (schemaVersion absent or 1) on top of the merged state, before sanitising.
        /// Dropped (unknown fields, ignored by the merge): ascensions, ascendPoints, perks, vows, justAscended,
        /// perkShopSeen, ascendPrompt, dragonBlessed, the gate's offered/offerings. Then:
        /// <list type="bullet">
        /// <item>every owned perk is recorded in <c>legacyPerks</c>; perks with a requester successor keep working as
        /// utility <c>bonuses</c> (same level); Fleet Hands moves out of the stored hand cap into the "hands" bonus;</item>
        /// <item>a built or ghost Ascension Gate is removed: its paid cost (built = the full legacy cost) drops at its
        /// cell, a built gate's offerings drop below the Altar — ground items (the Heavenly Gate must be built on
        /// Celestial Peak);</item>
        /// <item>the old ending flag (the dragon card) no longer counts: <c>endingSeen</c> restarts false;</item>
        /// <item>a veteran (ascended at least once) on an older quest chain skips the tutorial chain;</item>
        /// <item>unlocked Islands, unlock installments, other buildings and their recipes are untouched.</item>
        /// </list>
        /// </summary>
        public static void MigrateFromV1(GameState s, JsonObject raw, GameConfig cfg, int savedGrid = 0)
        {
            if (savedGrid <= 0) savedGrid = cfg.grid.cells;     // positions are still on the saved grid here
            // perks → legacy record + successor bonuses
            s.legacyPerks = new ItemCounts();
            s.bonuses ??= new ItemCounts();
            if (raw.Get("perks") is JsonObject perks)
                foreach (var e in perks.Entries)
                {
                    if (string.IsNullOrEmpty(e.Key) || !(e.Value is double d) || !(d >= 1)) continue;
                    int lvl = (int)Math.Min(MaxBonusLevel, Math.Floor(d));
                    s.legacyPerks.Set(e.Key, lvl);
                    if (Array.IndexOf(BonusKeys, e.Key) >= 0) s.bonuses.Set(e.Key, Math.Max(s.bonuses.Get(e.Key), lvl));
                }
            int hands = s.legacyPerks.Get("hands");
            if (hands > 0) s.handCap = Math.Max(cfg.balance.handCap, s.handCap - HandSystem.HandsPerBonus * hands);

            s.endingSeen = false;
            s.ascended = false;

            // a veteran on an older quest chain skips the tutorial (was: ascensions > 0 ⇒ chain finished)
            int ascensions = raw.Get("ascensions") is double asc && asc > 0 ? (int)asc : 0;
            if (ascensions > 0 && s.quest != null && s.quest.chain != cfg.balance.questChain)
            {
                s.quest.chain = cfg.balance.questChain;
                s.quest.idx = cfg.quests.Count;
            }

            // Ascension Gates (built or ghost) → refunds on the ground; the building goes
            if (!(raw.Get("areas") is List<object> rawAreas)) return;
            foreach (var ra in rawAreas)
            {
                if (!(ra is JsonObject rao) || !(rao.Get("key") is string key) || !(rao.Get("buildings") is List<object> rbs)) continue;
                var area = s.areas?.Find(x => x != null && x.key == key);
                if (area == null || cfg.Region(key) == null) continue;
                foreach (var rb in rbs)
                {
                    if (!(rb is JsonObject bo) || !(bo.Get("type") is string ty) || ty != LegacyGateType) continue;
                    int row = bo.Get("row") is double rr ? (int)rr : 0, col = bo.Get("col") is double cc ? (int)cc : 0;
                    bool built = bo.Get("built") is bool bb && bb;
                    double gx = (col + 2.5) * cfg.grid.cell, gy = (row + 2.5) * cfg.grid.cell;   // 5×5 footprint centre
                    var refund = new ItemCounts();
                    if (built) foreach (var c in LegacyGateCost) refund.Add(c.item, c.qty);
                    else if (bo.Get("paid") is JsonObject po)
                        foreach (var e in po.Entries) if (e.Value is double q && q >= 1) refund.Add(e.Key, (int)Math.Floor(q));
                    DropRefund(area, cfg, refund, gx, gy, savedGrid);
                    if (built)
                    {
                        var (ax, ay) = AltarDropPx(s, cfg, savedGrid);
                        DropRefund(s.Area("center") ?? area, cfg, LegacyOfferings(bo), ax, ay, savedGrid);
                    }
                }
                area.buildings?.RemoveAll(x => x != null && x.type == LegacyGateType);
            }
        }

        /// <summary>
        /// ADR 0007 Phase 2 (schema 3): Island unlocks move from per-Island steles to Tributes at the Sky-Bridge Shrine
        /// in a fixed order. Unlocked Islands stay unlocked even out of order. Installments toward the Shrine's next
        /// Island stay paid up to its Tribute; everything else that was paid (other Islands, items the Tribute does not
        /// take, the excess) drops as ground items in front of the Shrine. The Shrine building itself is inserted at
        /// boot (ShrineSystem.EnsurePlaced), nudging anything on its footprint.
        /// </summary>
        public static void MigrateToV3(GameState s, GameConfig cfg)
        {
            cfg.Build();
            var paidIn = s.world?.unlockPaid;
            if (paidIn == null || paidIn.Count == 0) return;
            string next = null;
            foreach (var k in cfg.ShrineOrder) if (!s.world.IsUnlocked(k)) { next = k; break; }
            var refund = new ItemCounts();
            var kept = new List<RegionPaid>();
            foreach (var e in paidIn)
            {
                if (e?.paid == null) continue;
                var reg = e.region == next ? cfg.Region(next) : null;
                var keep = new ItemCounts();
                foreach (var p in e.paid)
                {
                    if (!(p.qty > 0)) continue;
                    int cap = 0;
                    if (reg != null) foreach (var t in reg.tribute) if (t.item == p.item) cap = Math.Max(1, t.qty);
                    int k = Math.Min(cap, p.qty);
                    if (k > 0) keep.Set(p.item, k);
                    if (p.qty - k > 0) refund.Add(p.item, p.qty - k);
                }
                if (keep.Count > 0) kept.Add(new RegionPaid { region = e.region, paid = keep });
            }
            s.world.unlockPaid = kept;
            var area = s.Area(cfg.balance.shrine.area);
            if (area == null || refund.Count == 0) return;
            var (w, h) = cfg.BuildingSize(cfg.balance.shrine.building);
            DropRefund(area, cfg, refund, (cfg.balance.shrine.col + w / 2.0) * cfg.grid.cell, (cfg.balance.shrine.row + h + 1.5) * cfg.grid.cell);
        }

        /// <summary>
        /// ADR 0007 Phase 3 (schema 4): requesters arrive. Each owned pre-ADR-0007 perk with a requester successor marks that
        /// request done ("gifted", recorded in <c>requests.gifted</c>; its bonus is raised to the reward level, never
        /// lowered). The NPC buildings themselves are inserted at boot (RequesterSystem.EnsurePlaced, nearest free spot).
        /// </summary>
        public static void MigrateToV4(GameState s, GameConfig cfg)
        {
            cfg.Build();
            RequesterSystem.GiftLegacyPerks(s, cfg);
        }

        /// <summary>
        /// ADR 0007 Phase 4 (schema 5): four new Islands slot into the Shrine order before Celestial Peak (Lotus Marsh, Thunder
        /// Crag, Azure Beast Ravine, Tribulation Peak; their AreaStates are added locked by the sanitiser, their NPCs at boot).
        /// <list type="bullet">
        /// <item>Unlocked Islands stay unlocked (an opened Celestial Peak stays open; the Shrine then offers Lotus Marsh).</item>
        /// <item>Shrine installments: kept only toward the Shrine's new next Island, capped at its Tribute; the rest (e.g. the
        /// interim 7-Island Celestial Tribute) drops in front of the Shrine (the schema 3 rule, re-run on the new order).</item>
        /// <item>Request installments: capped at each request's current needs; the excess (e.g. Spirit Jade paid toward Elder
        /// Xuan's interim gate request, now Tribulation Essence) drops in front of its NPC.</item>
        /// <item>Pre-ADR-0007 perks whose successor request arrives now (Tireless Wisps, Wisp Gale, Eternal Haste, Battle Fury,
        /// Heaven's Favor) gift that request.</item>
        /// </list>
        /// </summary>
        public static void MigrateToV5(GameState s, GameConfig cfg)
        {
            cfg.Build();
            MigrateToV3(s, cfg);
            RequesterSystem.GiftLegacyPerks(s, cfg);
            var rq = s.requests;
            if (rq?.paid == null) return;
            foreach (var e in rq.paid)
            {
                if (e?.paid == null) continue;
                var q = cfg.Request(e.id);
                var owner = cfg.RequestOwner(e.id);
                if (q == null || owner == null) continue;
                var refund = new ItemCounts();
                var keep = new ItemCounts();
                foreach (var p in e.paid)
                {
                    if (!(p.qty > 0)) continue;
                    int cap = 0;
                    foreach (var n in q.needs) if (n.item == p.item) cap = Math.Max(1, n.qty);
                    int k = Math.Min(cap, p.qty);
                    if (k > 0) keep.Set(p.item, k);
                    if (p.qty - k > 0) refund.Add(p.item, p.qty - k);
                }
                e.paid = keep;
                if (refund.Count == 0) continue;
                var area = s.Area(owner.area);
                if (area == null) continue;
                var npc = area.buildings?.Find(b => b != null && b.type == owner.building);
                int row = npc != null ? npc.row : owner.row, col = npc != null ? npc.col : owner.col;
                var (w, h) = cfg.BuildingSize(owner.building);
                DropRefund(area, cfg, refund, (col + w / 2.0) * cfg.grid.cell, (row + h + 1.0) * cfg.grid.cell);
            }
            rq.paid.RemoveAll(e => e?.paid == null || e.paid.Count == 0);
        }

        /// <summary>The gate's offerings per item (≤ 2 each, ≤ 6 total); a count-only save attributes from the last item.</summary>
        static ItemCounts LegacyOfferings(JsonObject gate)
        {
            var off = new ItemCounts();
            int total = 0;
            if (gate.Get("offered") is JsonObject od)
            {
                foreach (var it in LegacyOfferingItems)
                {
                    int q = od.Get(it) is double d ? (int)Math.Max(0, Math.Min(Math.Min(LegacyOfferingPerType, Math.Floor(d)), LegacyOfferingCap - total)) : 0;
                    if (q > 0) { off.Set(it, q); total += q; }
                }
            }
            else if (gate.Get("offerings") is double n0 && n0 >= 1)
            {
                int n = (int)Math.Min(LegacyOfferingCap, Math.Floor(n0));
                for (int i = LegacyOfferingItems.Length - 1; i >= 0 && n > 0; i--)
                {
                    int q = Math.Min(LegacyOfferingPerType, n);
                    off.Set(LegacyOfferingItems[i], q); n -= q;
                }
            }
            return off;
        }

        /// <summary>Just below the Altar (building "center" on the Center Island); the Island's middle when missing.</summary>
        static (double x, double y) AltarDropPx(GameState s, GameConfig cfg, int cells)
        {
            var altar = s.Area("center")?.buildings?.Find(b => b != null && b.type == "center");
            if (altar == null) return (cells * cfg.grid.cell / 2.0, cells * cfg.grid.cell / 2.0);
            var (w, h) = cfg.BuildingSize("center");
            return ((altar.col + w / 2.0) * cfg.grid.cell, (altar.row + h + 1.0) * cfg.grid.cell);
        }

        /// <summary>Refund as ground items (one per unit, small deterministic spread) with fresh ids; unknown items skipped.</summary>
        static void DropRefund(AreaState area, GameConfig cfg, ItemCounts items, double x, double y, int cells = 0)
        {
            if (items == null || items.Count == 0) return;
            area.ground ??= new List<GroundItem>();
            int next = Math.Max(1, area.nextGroundId);
            foreach (var g in area.ground) if (g != null && g.id >= next) next = g.id + 1;
            double px = (cells > 0 ? cells : cfg.grid.cells) * cfg.grid.cell;
            int k = 0;
            foreach (var e in items)
            {
                if (!cfg.IsItem(e.item)) continue;
                for (int i = 0; i < e.qty; i++, k++)
                {
                    double gx = Math.Max(0, Math.Min(px - 1, x + (k % 7 - 3) * 9.0));
                    double gy = Math.Max(0, Math.Min(px - 1, y + (k / 7 % 7 - 3) * 9.0));
                    area.ground.Add(new GroundItem { id = next++, item = e.item, x = gx, y = gy });
                }
            }
            area.nextGroundId = next;
        }

        // ================================================================
        // sanitisation (§1.5) — runs on every load; idempotent
        // ================================================================

        /// <summary>
        /// Apply the §1.5 sanitising rules to a merged state in place (unknown
        /// ids scrubbed, clamps, defaults). Exposed for tests / the
        /// idempotence check; <see cref="TryDeserialize"/> calls it.
        /// </summary>
        public static void Sanitize(GameState s, GameConfig cfg, double now) =>
            Sanitize(s, cfg, now, null, s.gridCells);

        static void Sanitize(GameState s, GameConfig cfg, double now, List<RegionFlag> freshUnlocked, int savedGrid)
        {
            cfg.Build();
            bool Live(string it) => cfg.IsItem(it);

            s.schemaVersion = GameState.SchemaVersion;
            s.build = new BuildUiState();

            // areas: one per config region, in region order (unknown keys dropped, missing ones fresh)
            var savedAreas = s.areas ?? new List<AreaState>();
            s.areas = new List<AreaState>();
            foreach (var r in cfg.regions)
            {
                var a = savedAreas.Find(x => x != null && x.key == r.key) ?? new AreaState(r.key);
                a.key = r.key;
                s.areas.Add(a);
            }

            // world.unlocked = fresh defaults ⊕ saved (known regions, region order)
            s.world ??= new WorldState();
            var savedFlags = s.world.unlocked ?? new List<RegionFlag>();
            s.world.unlocked = new List<RegionFlag>();
            foreach (var r in cfg.regions)
            {
                var sf = savedFlags.Find(x => x != null && x.region == r.key);
                var ff = freshUnlocked?.Find(x => x.region == r.key);
                bool def = ff?.unlocked ?? r.tribute.Count == 0;
                s.world.unlocked.Add(new RegionFlag { region = r.key, unlocked = sf != null ? sf.unlocked : def });
            }
            // world.unlockPaid: known, still-locked regions; live items > 0; no empty maps; one entry per region
            var paidIn = s.world.unlockPaid ?? new List<RegionPaid>();
            s.world.unlockPaid = new List<RegionPaid>();
            foreach (var e in paidIn)
            {
                if (e == null || cfg.Region(e.region) == null || s.world.IsUnlocked(e.region) || e.paid == null) continue;
                if (s.world.unlockPaid.Exists(x => x.region == e.region)) continue;
                ScrubCounts(e.paid, Live, positiveOnly: true);
                if (e.paid.Count > 0) s.world.unlockPaid.Add(e);
            }

            // hand
            s.hand = s.hand ?? new List<HandStack>();
            s.hand.RemoveAll(h => h == null || !Live(h.item) || !(h.qty > 0));
            if (s.handCap <= 0) s.handCap = cfg.balance.handCap;
            if (s.handLevel < 0) s.handLevel = 0;

            // upgrade job: needs a needs map (legacy single-item jobs dropped)
            if (s.upgradeJob != null && (s.upgradeJob.needs == null || s.upgradeJob.paid == null)) s.upgradeJob = null;

            // dragon
            s.dragon ??= new DragonState();
            s.dragon.paid ??= new ItemCounts();
            ScrubCounts(s.dragon.paid, Live, positiveOnly: false);
            s.dragon.stage = Math.Max(0, Math.Min(s.dragon.stage, cfg.dragonStages.Count));
            if (!Finite(s.dragon.msgUntil)) s.dragon.msgUntil = 0;
            s.dragonScaleAt = 0;   // JS loadState never restores it: the scale timer restarts on every load (parity-audit-sim L1)

            // buffs
            if (s.buff != null && (!Finite(s.buff.until) || cfg.DragonBuff(s.buff.kind) == null)) s.buff = null;
            if (s.combatBuff != null && !Finite(s.combatBuff.until)) s.combatBuff = null;

            // utility bonuses (ADR 0007): known keys, 1..MaxBonusLevel; the legacy perk record: positive levels
            s.bonuses ??= new ItemCounts();
            ScrubCounts(s.bonuses, k => IsBonusKey(k, cfg), positiveOnly: true);
            foreach (var e in s.bonuses) if (e.qty > MaxBonusLevel) e.qty = MaxBonusLevel;
            s.legacyPerks ??= new ItemCounts();
            ScrubCounts(s.legacyPerks, k => k.Length > 0, positiveOnly: true);
            if (!s.ascended) s.endingSeen = false;   // the ending card can only have been seen after ascending
            SanitizeRequests(s, cfg);

            // legacy offline stamps (unused, ADR 0002)
            if (!Finite(s.lastSeen)) s.lastSeen = double.NaN;
            if (!(Finite(s.offlineAwayFrom) && Finite(s.lastSeen) && s.offlineAwayFrom < s.lastSeen)) s.offlineAwayFrom = double.NaN;

            s.stats ??= new GameStats();
            s.flow ??= new FlowLedger();
            s.flow.Sanitize(Live);

            // quest cursor (chain stamp mismatch: a veteran skips to the end)
            s.quest ??= new QuestState();
            bool legacyChain = s.quest.chain != cfg.balance.questChain;
            int oldChain = s.quest.chain;
            s.quest.chain = cfg.balance.questChain;
            if (legacyChain && s.won) s.quest.idx = cfg.quests.Count;
            else if (legacyChain && RemapQuestIdx(oldChain, s.quest.idx, cfg, out int remapped)) s.quest.idx = remapped;
            else s.quest.idx = Math.Max(0, Math.Min(s.quest.idx, cfg.quests.Count));

            // build-menu reveal
            var bt = new List<string>();
            foreach (var t in s.builtTypes ?? new List<string>()) if (cfg.Building(t) != null && !bt.Contains(t)) bt.Add(t);
            s.builtTypes = bt;
            s.buildSeen ??= new ItemCounts();
            foreach (var e in new List<ItemQty>(s.buildSeen.entries))
            {
                if (cfg.Building(e.item) == null || !(e.qty > 0)) s.buildSeen.Remove(e.item);
                else if (e.qty > 2) s.buildSeen.Set(e.item, 2);
            }

            // per-area scrub
            bool regrid = savedGrid != cfg.grid.cells;
            s.gridCells = cfg.grid.cells;
            s.parked ??= new List<ParkedBuilding>();
            foreach (var a in s.areas) SanitizeArea(s, a, cfg, now, regrid, Live);
            SanitizeBridges(s, cfg, now, Live);
            SanitizeParked(s, cfg, Live);

            // whatever non-finite double is left (no rule above) becomes 0
            ZeroNonFinite(s, 0);
        }

        static void SanitizeArea(GameState s, AreaState a, GameConfig cfg, double now, bool regrid, Func<string, bool> Live)
        {
            var reg = cfg.Region(a.key);
            a.nodes ??= new List<Node>();
            a.ground ??= new List<GroundItem>();
            a.buildings ??= new List<Building>();
            a.spawnQueue ??= new List<SpawnQueueEntry>();
            a.genTimers ??= new List<double>();
            a.enemies ??= new List<Enemy>();
            a.enemyRespawns ??= new List<double>();
            a.wisps ??= new List<Wisp>();
            a.upgrades ??= new AreaUpgrades();
            a.upgrades.paid ??= new ItemCounts();
            a.autoSkip ??= new List<string>();

            a.enemyRespawns.RemoveAll(t => !Finite(t));
            a.genTimers.RemoveAll(t => !Finite(t));
            if (regrid)
            {
                a.nodes.Clear(); a.spawnQueue.Clear(); a.enemies.Clear(); a.genTimers.Clear(); a.enemyRespawns.Clear();
            }

            // nodes: only what the CURRENT config still spawns/places (+ the centre's deco rings, kept so a
            // round trip is exact — the JS regenerated them, initArea only refills when none exist)
            a.nodes.RemoveAll(n => n == null || !(n.size > 0) ||
                !(n.deco && n.kind == "deco" ? a.key == "center"
                  : n.isFixed ? reg.fixtures.Exists(fx => fx.kind == n.kind)
                  : reg.spawners.Exists(sp => sp.kind == n.spawnerKind)));
            // spawner nodes that stand outside their spawner's zone go (2026-11-09: fish / algae moved from the Fishing
            // centre to the drawn pond); InitArea refills each spawner to its target inside the zone on boot
            a.nodes.RemoveAll(n => !n.isFixed && !n.deco && !InSpawnerZone(cfg, reg, n));
            a.spawnQueue.RemoveAll(e => e == null || !Finite(e.at) || !reg.spawners.Exists(sp => sp.kind == e.kind));
            a.buildings.RemoveAll(b => b == null || cfg.Building(b.type) == null);
            // a building off the grid (damaged save) cannot be reached: it waits for a free place instead
            a.buildings.RemoveAll(b =>
            {
                var (w, h) = cfg.BuildingSize(b.type);
                if (GridShrink.IsFixed(cfg.Building(b.type)) || b.row >= 0 && b.col >= 0 && b.row <= cfg.grid.cells - h && b.col <= cfg.grid.cells - w) return false;
                s.parked.Add(new ParkedBuilding { area = a.key, building = b });
                return true;
            });

            // config-owned node fields follow the current config (same expressions as placeFixture / spawnFromSpawner)
            foreach (var n in a.nodes)
            {
                if (n.deco && n.kind == "deco") continue;
                if (n.isFixed)
                {
                    var fx = reg.fixtures.Find(f => f.kind == n.kind);
                    n.swingMs = fx.swingMs > 0 ? fx.swingMs : 1000;
                    n.sprite = string.IsNullOrEmpty(fx.sprite) ? "⛰️" : fx.sprite;
                    n.clicksPerDrop = fx.clicksPerDrop; n.dropItem = fx.drop;
                    n.dropMin = fx.dropMin; n.dropMax = fx.dropMax;
                    n.rareDrop = RareDrop.IsSet(fx.rareDrop) ? fx.rareDrop : null;
                }
                else
                {
                    var sp = reg.spawners.Find(x => x.kind == n.spawnerKind);
                    n.swingMs = sp.swingMs > 0 ? sp.swingMs : 350;
                    n.sprite = string.IsNullOrEmpty(sp.sprite) ? null : sp.sprite;
                }
                if (n.tier != 1)
                {
                    n.tier = 1;
                    int h1 = reg.tiers.Count > 0 && reg.tiers[0].hits > 0 ? reg.tiers[0].hits : 1;
                    if (n.useTiers) n.hitsLeft = Math.Min(n.hitsLeft > 0 ? n.hitsLeft : 1, h1);
                }
                if (n.pending != null) ScrubCounts(n.pending, Live, positiveOnly: false);
                if (!Finite(n.regrowSec) || n.regrowSec < 0) n.regrowSec = 0;
            }

            // ground: live items at finite spots; crafted ⇒ never gen
            a.ground.RemoveAll(g => g == null || !Live(g.item) || !Finite(g.x) || !Finite(g.y));
            foreach (var g in a.ground) if (g.crafted) g.gen = false;

            a.enemies.RemoveAll(e => e == null || !Finite(e.x) || !Finite(e.y) || !(e.hp > 0));
            foreach (var e in a.enemies)
            {
                if (e.maxHp < e.hp) e.maxHp = e.hp;
                if (!Finite(e.tx)) e.tx = e.x;
                if (!Finite(e.ty)) e.ty = e.y;
            }

            a.wisps.RemoveAll(w => w == null || !Live(w.item) || !Finite(w.x) || !Finite(w.y));
            foreach (var w in a.wisps)
            {
                // a flight without parameters restarts from where it is
                if (!Finite(w.t0)) { w.x0 = w.x; w.y0 = w.y; w.t0 = now; }
                if (!Finite(w.x0) || !Finite(w.y0)) { w.x0 = w.x; w.y0 = w.y; }
                if (!Finite(w.sp) || w.sp < 50) w.sp = 170;
            }

            var ids = new HashSet<int>();
            foreach (var b in a.buildings) ids.Add(b.id);
            foreach (var b in a.buildings) SanitizeBuilding(b, ids, cfg, Live);

            a.upgrades.maxTier = 1;

            // id counters always ahead of every live id (guards hand-edited saves)
            foreach (var n in a.nodes) if (n.id >= a.nextNodeId) a.nextNodeId = n.id + 1;
            foreach (var g in a.ground) if (g.id >= a.nextGroundId) a.nextGroundId = g.id + 1;
            foreach (var b in a.buildings) if (b.id >= a.nextBuildId) a.nextBuildId = b.id + 1;
            foreach (var e in a.enemies) if (e.id >= a.nextEnemyId) a.nextEnemyId = e.id + 1;
            foreach (var w in a.wisps) if (w.id >= a.nextWispId) a.nextWispId = w.id + 1;
            if (a.nextNodeId < 1) a.nextNodeId = 1;
            if (a.nextGroundId < 1) a.nextGroundId = 1;
            if (a.nextBuildId < 1) a.nextBuildId = 1;
            if (a.nextEnemyId < 1) a.nextEnemyId = 1;
            if (a.nextWispId < 1) a.nextWispId = 1;
        }

        /// <summary>One building's own fields; <paramref name="ids"/> = the building ids on its Island (links to anything else go).</summary>
        static void SanitizeBuilding(Building b, HashSet<int> ids, GameConfig cfg, Func<string, bool> Live)
        {
            var def = cfg.Building(b.type);
            b.paid ??= new ItemCounts();
            ScrubCounts(b.paid, Live, positiveOnly: false);
            b.inv?.RemoveAll(st => st == null || !Live(st.item) || !(st.qty > 0));
            b.links?.RemoveAll(l => l == null || !ids.Contains(l.from) || !ids.Contains(l.to));
            if (b.item != null && !Live(b.item)) { b.item = null; b.qty = 0; }
            if (b.qty < 0) b.qty = 0;
            if (b.connIdx < 0) b.connIdx = 0;

            if (def.roster.enabled)
            {
                if (b.disciples < 0) b.disciples = 0;
                if (b.buns < 0) b.buns = 0;
            }

            if (def.IsConverter)
            {
                if (b.recipe < 0 || b.recipe >= def.recipes.Count) b.recipe = 0;
                if (b.stock != null) ScrubCounts(b.stock, Live, positiveOnly: false);
                if (!Finite(b.smeltDoneAt) || b.smeltDoneAt < 0) b.smeltDoneAt = 0;
                if (def.fuel)
                {
                    if (b.fuelQ != null)
                    {
                        b.fuelQ.RemoveAll(f => f == null || !cfg.IsFuel(f.item) || !Finite(f.rem) || !(f.rem > 0));
                        foreach (var f in b.fuelQ) f.total = cfg.FuelMs(f.item);
                        int slots = cfg.balance.fuelSlots;
                        if (b.fuelQ.Count > slots) b.fuelQ.RemoveRange(slots, b.fuelQ.Count - slots);
                    }
                    if (!Finite(b.fuelBurnAt)) b.fuelBurnAt = 0;
                }
            }
        }

        /// <summary>
        /// Parked buildings (ADR 0008): known, movable types only, the same field rules as standing ones; no links and no bridge
        /// partner (their ids belong to an Island they left). An unknown home Island becomes the Shrine's.
        /// </summary>
        static void SanitizeParked(GameState s, GameConfig cfg, Func<string, bool> Live)
        {
            var none = new HashSet<int>();
            s.parked.RemoveAll(p => p?.building == null || cfg.Building(p.building.type) == null || GridShrink.IsFixed(cfg.Building(p.building.type)));
            foreach (var p in s.parked)
            {
                if (cfg.Region(p.area) == null) p.area = cfg.balance.shrine.area;
                var b = p.building;
                SanitizeBuilding(b, none, cfg, Live);
                b.pairIsland = null; b.pairId = 0; b.pairSends = false;
            }
        }

        /// <summary>
        /// Spirit Bridges (ADR 0003): a pair survives only when both ends are bridges pointing at
        /// each other with opposite roles (else both ends are cleared); sky wisps need known
        /// Islands, a live item and finite coordinates. Runs after the per-area scrub; idempotent.
        /// </summary>
        static void SanitizeBridges(GameState s, GameConfig cfg, double now, Func<string, bool> Live)
        {
            bool IsBridge(Building b) => b != null && cfg.Building(b.type)?.bridge.enabled == true;
            foreach (var a in s.areas)
                foreach (var b in a.buildings)
                {
                    if (b.pairIsland == null) { b.pairId = 0; b.pairSends = false; continue; }
                    var o = IsBridge(b) && b.pairIsland != a.key ? s.Area(b.pairIsland)?.BuildingById(b.pairId) : null;
                    bool ok = IsBridge(o) && o.pairIsland == a.key && o.pairId == b.id && o.pairSends != b.pairSends;
                    if (!ok) { b.pairIsland = null; b.pairId = 0; b.pairSends = false; }
                }
            s.skyWisps ??= new List<SkyWisp>();
            s.skyWisps.RemoveAll(w => w == null || !Live(w.item) || cfg.Region(w.fromIsland) == null || cfg.Region(w.toIsland) == null
                                      || !Finite(w.x) || !Finite(w.y) || !Finite(w.sx) || !Finite(w.sy) || !Finite(w.tx) || !Finite(w.ty));
            foreach (var w in s.skyWisps)
            {
                if (!Finite(w.t0)) { w.x0 = w.x; w.y0 = w.y; w.t0 = now; }
                if (!Finite(w.x0) || !Finite(w.y0)) { w.x0 = w.x; w.y0 = w.y; }
                if (!Finite(w.sp) || w.sp < 50) w.sp = 170;
                if (w.qty < 1) w.qty = 1;
                if (w.id >= s.nextSkyWispId) s.nextSkyWispId = w.id + 1;
            }
            if (s.nextSkyWispId < 1) s.nextSkyWispId = 1;
        }

        /// <summary>Drop entries whose key fails <paramref name="keep"/> (and non-positive ones when asked).</summary>
        /// <summary>A known utility bonus key: a retired perk id with a successor, or any bonus a request of this config grants.</summary>
        static bool IsBonusKey(string k, GameConfig cfg)
        {
            if (Array.IndexOf(BonusKeys, k) >= 0) return true;
            foreach (var rq in cfg.Requesters)
                foreach (var q in rq.requests)
                    foreach (var b in q.reward.bonus) if (b.item == k) return true;
            return false;
        }

        /// <summary>
        /// Requester progress (ADR 0007 §4): unknown / duplicate request ids dropped from done, gifted and picks; a pick of a
        /// finished request cleared; installments only for known, unfinished requests, each item capped at that request's
        /// need (excess and unknown items dropped). Rewards are not re-applied here (bonuses are saved state).
        /// </summary>
        static void SanitizeRequests(GameState s, GameConfig cfg)
        {
            var r = s.requests ??= new RequestState();
            r.done ??= new List<string>(); r.paid ??= new List<RequestPaid>(); r.picked ??= new List<RequestPick>(); r.gifted ??= new List<string>();
            var seen = new HashSet<string>();
            r.done.RemoveAll(id => id == null || cfg.Request(id) == null || !seen.Add(id));
            var seenG = new HashSet<string>();
            r.gifted.RemoveAll(id => id == null || !r.done.Contains(id) || !seenG.Add(id));
            var seenP = new HashSet<string>();
            r.picked.RemoveAll(p => p == null || p.npc == null || cfg.Requester(p.npc) == null || p.id == null
                                    || cfg.RequestOwner(p.id) != cfg.Requester(p.npc) || r.done.Contains(p.id) || !seenP.Add(p.npc));
            var seenQ = new HashSet<string>();
            r.paid.RemoveAll(p => p == null || p.id == null || cfg.Request(p.id) == null || r.done.Contains(p.id) || !seenQ.Add(p.id));
            foreach (var p in r.paid)
            {
                p.paid ??= new ItemCounts();
                var q = cfg.Request(p.id);
                p.paid.entries.RemoveAll(e => e == null || e.item == null || !(e.qty > 0) || !q.needs.Exists(n => n.item == e.item));
                foreach (var e in p.paid) foreach (var n in q.needs) if (n.item == e.item && e.qty > n.qty) e.qty = n.qty;
            }
            r.paid.RemoveAll(p => p.paid.Count == 0);
        }

        static void ScrubCounts(ItemCounts c, Func<string, bool> keep, bool positiveOnly)
        {
            c.entries.RemoveAll(e => e == null || e.item == null || !keep(e.item) || (positiveOnly && !(e.qty > 0)));
        }

        /// <summary>Every non-finite double left in the graph ⇒ 0 (lastSeen / offlineAwayFrom: NaN = null, kept).</summary>
        static void ZeroNonFinite(object o, int depth)
        {
            if (o == null || depth > 32) return;
            var t = o.GetType();
            if (o is IList list)
            {
                var et = ListElementType(t);
                if (et == typeof(double))
                {
                    for (int i = 0; i < list.Count; i++) if (!Finite((double)list[i])) list[i] = 0.0;
                }
                else if (et != null && et.IsClass && et != typeof(string))
                    foreach (var x in list) ZeroNonFinite(x, depth + 1);
                return;
            }
            if (o is ItemCounts || o is string || !t.IsClass) return;
            foreach (var f in Fields(t))
            {
                if (f.FieldType == typeof(double))
                {
                    if (o is GameState && (f.Name == "lastSeen" || f.Name == "offlineAwayFrom")) continue;
                    if (!Finite((double)f.GetValue(o))) f.SetValue(o, 0.0);
                }
                else if (f.FieldType.IsClass && f.FieldType != typeof(string))
                    ZeroNonFinite(f.GetValue(o), depth + 1);
            }
        }
    }
}
