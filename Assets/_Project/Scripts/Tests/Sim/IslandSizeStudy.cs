using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using IdleGrounds.Sim;
using NUnit.Framework;

namespace IdleGrounds.Sim.Tests
{
    /// <summary>
    /// Tooling, not a regression test (ADR 0008): when the env var IG_SIZE_STUDY names a folder, the playthrough bot plays the
    /// real balance on an N x N grid and the end state (buildings, nodes, zones) is written as JSON plus a one-line summary.
    /// IG_SIZE_RUNS = comma-separated "N:band:seed:lane[:noreq|:expert]" (band = width of the corner / edge zones in cells,
    /// lane = free cells the bot keeps around a building). N 93 = the shipped layout, untouched. Skipped without the env var.
    /// </summary>
    [Category("Slow")]
    public class IslandSizeStudy
    {
        /// <summary>The shipped 93 layout re-laid on a smaller grid: edge bands of <paramref name="b"/> cells round the centre.</summary>
        public static void Relayout(GameConfig cfg, int n, int b, int scale = 0)
        {
            int old = cfg.grid.cells, ob = 25;
            if (n == old) return;
            int c = n - 2 * b, oc = old - 2 * ob, e = n - 1;
            // piecewise linear: bands scale with the band, the centre with the centre
            int M(int x) => x < ob ? x * b / ob : x < ob + oc ? b + (x - ob) * c / oc : n - b + (x - ob - oc) * b / ob;
            ZoneRect R(int r0, int c0, int r1, int c1) => new ZoneRect(r0, c0, r1, c1);
            int k = Math.Min(b, 13), f = (k - 9) / 2, mid = n / 2, g = n - k + f, t = Math.Max(b, 16), sf = (b - 9) / 2;   // corners stay as small as a 9 x 9 field allows
            var z = new Dictionary<string, List<ZoneRect>>
            {
                ["corners"] = new List<ZoneRect> { R(0, 0, k - 1, k - 1), R(0, n - k, k - 1, e), R(n - k, 0, e, k - 1), R(n - k, n - k, e, e) },
                ["cornerTL"] = new List<ZoneRect> { R(0, 0, k - 1, k - 1) },
                ["cornerTR"] = new List<ZoneRect> { R(0, n - k, k - 1, e) },
                ["cornerBL"] = new List<ZoneRect> { R(n - k, 0, e, k - 1) },
                ["cornerBR"] = new List<ZoneRect> { R(n - k, n - k, e, e) },
                ["centre"] = new List<ZoneRect> { R(b, b, n - b - 1, n - b - 1) },
                ["midTop"] = new List<ZoneRect> { R(0, mid - 10, t - 1, mid + 10) },
                ["midLeft"] = new List<ZoneRect> { R(mid - 7, 0, mid + 7, b - 1) },
                ["clayField"] = new List<ZoneRect> { R(g, g, g + 8, g + 8) },
                ["quarryField"] = new List<ZoneRect> { R(g, f, g + 8, f + 8) },
                ["springField"] = new List<ZoneRect> { R(f, f, f + 8, f + 8) },
                ["woodField"] = new List<ZoneRect> { R(t - 9, mid - 4, t - 1, mid + 4) },
                ["sandField"] = new List<ZoneRect> { R(mid - 4, sf, mid + 4, sf + 8) },
                ["peakHeart"] = new List<ZoneRect> { R(mid - 2, mid - 2, mid + 2, mid + 2) },
                ["treeSpot"] = new List<ZoneRect> { R(t - 5, mid - 2, t - 2, mid + 1) },     // south of the Shrine's clear rows
            };
            int mr = M(33) + 1, mc = M(29) + 1, mr1 = n - 1 - mr, mc1 = n - 1 - mc;
            z["marsh"] = new List<ZoneRect> { R(mr, mc, mr1, mc1) };
            z["marshShore"] = new List<ZoneRect> { R(b, b, mr - 1, n - b - 1), R(mr1 + 1, b, n - b - 1, n - b - 1), R(mr, b, mr1, mc - 1), R(mr, mc1 + 1, mr1, n - b - 1) };
            cfg.zones.Clear();
            foreach (var kv in z) cfg.zones.Add(new ZoneDef { key = kv.Key, rects = kv.Value });
            foreach (var reg in cfg.regions)
            {
                foreach (var fx in reg.fixtures) if (fx.zone == "midTop") fx.zone = "treeSpot";
                // same slots, pitch shorter by the smaller square and the narrower coasts
                double pitch = (n + 26) / 125.0;
                reg.islandCol = (int)Math.Round(reg.islandCol * pitch); reg.islandRow = (int)Math.Round(reg.islandRow * pitch);
            }
            foreach (var rq in cfg.balance.requesters) { rq.row = M(rq.row); rq.col = M(rq.col); }
            cfg.balance.shrine.col = mid - 2;
            cfg.grid.cells = n;
            cfg.grid.nodeScale = scale;
            cfg.Build();
        }

        static string Dump(Simulation sim)
        {
            var sb = new StringBuilder();
            sb.Append("{\"n\":").Append(sim.Ctx.N).Append(",\"areas\":{");
            bool first = true;
            foreach (var r in sim.Config.regions)
            {
                var a = sim.State.Area(r.key);
                sb.Append(first ? "" : ",").Append('"').Append(r.key).Append("\":{\"col\":").Append(r.islandCol).Append(",\"row\":").Append(r.islandRow).Append(",\"b\":["); first = false;
                sb.Append(string.Join(",", a.buildings.ConvertAll(b => { var (w, h) = sim.Config.BuildingSize(b.type); return $"[\"{b.type}\",{b.row},{b.col},{w},{h}]"; })));
                sb.Append("],\"nodes\":[").Append(string.Join(",", a.nodes.ConvertAll(x => $"[\"{x.kind}\",{x.row},{x.col},{x.size}]")));
                sb.Append("]}");
            }
            sb.Append("},\"zones\":{").Append(string.Join(",", sim.Config.zones.ConvertAll(q => $"\"{q.key}\":[" + string.Join(",", q.rects.ConvertAll(k => $"[{k.r0},{k.c0},{k.r1},{k.c1}]")) + "]")));
            return sb.Append("}}").ToString();
        }

        [Test]
        public void Run()
        {
            string dir = Environment.GetEnvironmentVariable("IG_SIZE_STUDY"), runs = Environment.GetEnvironmentVariable("IG_SIZE_RUNS");
            if (string.IsNullOrEmpty(dir) || string.IsNullOrEmpty(runs)) Assert.Ignore("IG_SIZE_STUDY / IG_SIZE_RUNS not set");
            Directory.CreateDirectory(dir);
            System.Threading.Tasks.Parallel.ForEach(runs.Split(','), new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 6 }, spec =>
            {
                var p = spec.Split(':');
                int n = int.Parse(p[0]), band = int.Parse(p[1]), lane = int.Parse(p[3]);
                string mode = p.Length > 4 ? p[4] : "";
                string name = spec.Replace(':', '-');
                try
                {
                    var cfg = SimTestUtil.LoadDataConfig();
                    Relayout(cfg, n, band, int.TryParse(Environment.GetEnvironmentVariable("IG_SIZE_NODESCALE"), out int ns) ? ns : 0);
                    // the scene's real Island places (the scene overrides WORLD.islands at boot): pos-<n>.json next to the results
                    string pf = Path.Combine(dir, "pos-" + n + ".json");
                    if (File.Exists(pf) && MiniJson.Parse(File.ReadAllText(pf)) is JsonObject po)
                        foreach (var reg in cfg.regions)
                            if (po.Get(reg.key) is List<object> xy) { reg.islandCol = (int)(double)xy[0]; reg.islandRow = (int)(double)xy[1]; }
                    string errs = string.Join("; ", cfg.Validate());
                    var sim = SimTestUtil.NewSim(out var clock, ulong.Parse(p[2]), cfg, init: false);
                    sim.State.starterPlaced = true;
                    sim.Boot();
                    var bot = new PlaythroughBot(sim, clock) { Lane = lane };
                    if (mode != "expert") bot.UseHumanPacing();
                    bot.Requests = mode != "noreq";
                    bot.Run(6L * 3600 * 1000);
                    var sb = new StringBuilder();
                    sb.Append($"{spec} ended={bot.Ended} at={PlaythroughBot.Fmt(bot.GameLength)} stuck={bot.Stuck.Count} viol={bot.Violations.Count} mid={bot.AutoRatio(0.4, 0.8):F1} scale={sim.Nodes.AreaScale()} errs=[{errs}] gaps(min):");
                    long prev = 0;
                    foreach (var (ms, what) in bot.Timeline)
                        if (what.StartsWith("island unlocked: ")) { sb.Append($" {what.Substring(17)} {(ms - prev) / 60000.0:F1}"); prev = ms; }
                    foreach (var s in bot.Stuck) sb.Append("\n  STUCK " + s);
                    foreach (var s in bot.Violations) sb.Append("\n  VIOL " + s);
                    File.WriteAllText(Path.Combine(dir, name + ".txt"), sb.ToString());
                    File.WriteAllText(Path.Combine(dir, name + ".json"), Dump(sim));
                    File.WriteAllText(Path.Combine(dir, name + ".save.json"), sim.SaveJson());
                }
                catch (Exception ex) { File.WriteAllText(Path.Combine(dir, name + ".txt"), spec + " EXCEPTION " + ex); }
            });
        }

        /// <summary>A completionist's Center base: three of every building that may stand there, plus a big logistics layer.</summary>
        static List<string> HeavySet(GameConfig cfg)
        {
            var l = new List<string>();
            foreach (var b in cfg.buildings)
            {
                if (b.indestructible || b.waterOnly || b.ending || b.requester || !string.IsNullOrEmpty(b.onlyArea) || b.key == "center" || b.key == "dragon") continue;
                int n = b.key switch { "storehouse" => 24, "wisp_lantern" => 30, "warding_seal" => 20, "gathering_stone" => 16, "spirit_bridge" => 10, "furnace_spirit" => 10, _ => 3 };
                for (int i = 0; i < n; i++) l.Add(b.key);
            }
            // big ones first, like a player who reserves room for the large machines
            l.Sort((a, b) => { var (aw, ah) = cfg.BuildingSize(a); var (bw, bh) = cfg.BuildingSize(b); int c = (bw * bh).CompareTo(aw * ah); return c != 0 ? c : string.CompareOrdinal(a, b); });
            return l;
        }

        /// <summary>Static packing: how many of the heavy set fit on the Center, and how many 3 x 3 buildings fit on each Island,
        /// at lanes of 1 and 2 free cells. IG_SIZE_RUNS here = "N:band,...".</summary>
        [Test]
        public void Capacity()
        {
            string runs = Environment.GetEnvironmentVariable("IG_SIZE_CAPACITY");
            string dir = Environment.GetEnvironmentVariable("IG_SIZE_STUDY");
            if (string.IsNullOrEmpty(runs) || string.IsNullOrEmpty(dir)) Assert.Ignore("IG_SIZE_CAPACITY not set");
            var sb = new StringBuilder();
            foreach (var spec in runs.Split(','))
            {
                var p = spec.Split(':');
                foreach (int lane in new[] { 1, 2 })
                {
                    var cfg = SimTestUtil.LoadDataConfig();
                    Relayout(cfg, int.Parse(p[0]), int.Parse(p[1]));
                    var sim = SimTestUtil.NewSim(out _, 777, cfg, init: false);
                    sim.State.starterPlaced = true;
                    sim.Boot();
                    var set = HeavySet(cfg);
                    int n = sim.Ctx.N, placed = 0, cells = 0;
                    foreach (var t in set)
                        if (Place(sim, "center", t, n / 2, n / 2, lane)) { placed++; var (w, h) = cfg.BuildingSize(t); cells += w * h; }
                    sb.Append($"N={n} lane={lane} heavy set on the Center {placed}/{set.Count} ({cells} cells); more storehouses there:");
                    int extra = 0;
                    while (Place(sim, "center", "storehouse", n / 2, n / 2, lane)) extra++;
                    sb.Append(extra + "; 3x3 per Island:");
                    foreach (var r in cfg.regions)
                    {
                        if (r.key == "center") continue;
                        int k = 0;
                        while (Place(sim, r.key, "storehouse", n / 2, n / 2, lane)) k++;
                        sb.Append($" {r.key} {k}");
                    }
                    if (lane == 2) File.WriteAllText(Path.Combine(dir, $"cap-{n}.json"), DumpCenter(sim));
                    sb.AppendLine();
                }
            }
            File.WriteAllText(Path.Combine(dir, "capacity.txt"), sb.ToString());
        }

        static string DumpCenter(Simulation sim) => Dump(sim);

        static bool Place(Simulation sim, string area, string type, int r0, int c0, int lane)
        {
            int n = sim.Ctx.N;
            var (w, h) = sim.Config.BuildingSize(type);
            var a = sim.State.Area(area);
            for (int d = 0; d < n; d++)
                for (int r = Math.Max(0, r0 - d); r <= Math.Min(n - h, r0 + d); r++)
                    for (int c = Math.Max(0, c0 - d); c <= Math.Min(n - w, c0 + d); c++)
                    {
                        if (Math.Max(Math.Abs(r - r0), Math.Abs(c - c0)) != d) continue;
                        bool near = false;
                        foreach (var b in a.buildings)
                        {
                            var (bw, bh) = sim.Config.BuildingSize(b.type);
                            if (b.row < r + h + lane && b.row + bh + lane > r && b.col < c + w + lane && b.col + bw + lane > c) { near = true; break; }
                        }
                        if (near || !sim.World.CanPlaceBuilding(area, r, c, type)) continue;
                        a.buildings.Add(new Building { id = a.nextBuildId++, type = type, row = r, col = c, built = true });
                        sim.Ctx.Occupancy.BumpEpoch();
                        return true;
                    }
            return false;
        }
    }
}
