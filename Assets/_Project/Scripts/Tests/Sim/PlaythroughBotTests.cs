using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;

namespace IdleGrounds.Sim.Tests
{
    /// <summary>
    /// Completability + pacing: a deterministic bot (<see cref="PlaythroughBot"/>) plays fresh runs through the
    /// Simulation API only — quests, dragon tributes, island unlocks, Spirit Bridges, Altar upgrades, Automation,
    /// generator buildings, disciples, pills, talismans, the Heavenly Gate on Celestial Peak — and must reach the
    /// ending, "Ascend to Immortality" (ADR 0007; 50 ms ticks, automation every 1 s). The real-balance runs are
    /// the ADR 0004 regression gauge (human ending 2–3 h until the ADR 0007 balance pass retunes it, expert ≥ 1.5 h,
    /// hands first / machines 5×+ by mid-game).
    /// See docs/port/playthrough-report.md and docs/port/balance-pass-1.md.
    /// </summary>
    public class PlaythroughBotTests
    {
        const long CapMs = 8L * 3600 * 1000;
        const long Min = 60000, Hour = 60 * Min;

        static PlaythroughBot Play(ulong seed, bool testMode, bool human, bool requests = true)
        {
            var cfg = SimTestUtil.LoadConfig();
            cfg.test.enabled = testMode;
            var sim = SimTestUtil.NewSim(out var clock, seed, cfg, init: false);
            sim.State.starterPlaced = true;          // owner 2026-10-13: a new game starts with no buildings placed
            sim.Boot();
            var bot = new PlaythroughBot(sim, clock);
            if (human) bot.UseHumanPacing();
            bot.Requests = requests;
            bot.Run(CapMs);
            TestContext.WriteLine(Report(bot));
            return bot;
        }

        static string Report(PlaythroughBot bot)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"ended={bot.Ended} at={PlaythroughBot.Fmt(System.Math.Max(0, bot.EndedAt))} ticks={bot.Ticks} sky={bot.SkyDelivered}");
            foreach (var t in bot.Timeline) sb.AppendLine("  " + PlaythroughBot.Fmt(t.ms) + "  " + t.what);
            foreach (var p in bot.Phases) sb.AppendLine("  phase " + p.phase + " " + PlaythroughBot.Fmt(p.ms));
            foreach (var kv in bot.IdleTicks) sb.AppendLine("  idle " + kv.Key + " " + PlaythroughBot.Fmt(kv.Value * PlaythroughBot.TickMs));
            foreach (var s in bot.Stuck) sb.AppendLine("  STUCK " + s);
            foreach (var s in bot.Violations) sb.AppendLine("  VIOLATION " + s);
            foreach (var s in bot.Notes) sb.AppendLine("  note " + s);
            foreach (var s in bot.Investments) sb.AppendLine("  invest " + s);
            sb.AppendLine($"  production: hand={bot.ProdHand} auto={bot.ProdAuto} crafted={bot.ProdCrafted}");
            foreach (var w in bot.Share)
                sb.AppendLine($"  share {PlaythroughBot.Fmt(w.startMs)} hand={w.hand} auto={w.auto} crafted={w.crafted} auto/hand={(w.hand == 0 ? double.PositiveInfinity : (double)w.auto / w.hand):F1}"
                    + (w.hand > 0 ? " | hand: " + Top(w.handByItem) : "") + (w.auto > 0 ? " | auto: " + Top(w.autoByItem) : "")
                    + (w.autoSkips.Count > 0 ? " | auto skipped (s): " + Top(w.autoSkips) : ""));
            sb.AppendLine("  hand by item: " + Top(bot.HandByItem, 12));
            sb.AppendLine("  auto by item: " + Top(bot.AutoByItem, 12));
            sb.AppendLine($"  game {PlaythroughBot.Fmt(bot.GameLength)} auto/hand first 20%={bot.AutoRatio(0, 0.2):F2} mid (40-80%)={bot.AutoRatio(0.4, 0.8):F2} last 20%={bot.AutoRatio(0.8, 1.01):F2}");
            return sb.ToString();
        }

        static string Top(Dictionary<string, long> d, int n = 4) =>
            string.Join(", ", d.OrderByDescending(kv => kv.Value).Take(n).Select(kv => kv.Key + " " + kv.Value));

        static void AssertCompleted(PlaythroughBot bot)
        {
            Assert.IsEmpty(bot.Violations, "world invariants held every tick");
            Assert.IsEmpty(bot.Stuck, "bot never got stuck");
            Assert.IsTrue(bot.Ended, "reached the ending within the cap");
            Assert.Less(bot.EndedAt, CapMs);
            var tl = bot.Timeline.Select(t => t.what).ToList();
            Assert.IsTrue(tl.Exists(t => t.Contains("AWAKENED")), "dragon awakened");
            Assert.IsTrue(tl.Exists(t => t.Contains("first heavenly_gate built (celestial)")), "Heavenly Gate raised on Celestial Peak");
            Assert.IsTrue(tl.Exists(t => t.Contains("ASCENDED TO IMMORTALITY")), "the ending played");
            Assert.IsTrue(bot.Sim.State.ascended && bot.Sim.State.endingSeen, "ending seen, free play continues");
            Assert.IsTrue(tl.Exists(t => t.Contains("spirit bridge fishing→center paired")), "bridge paired");
            Assert.Greater(bot.SkyDelivered, 0, "items crossed the sky");
        }

        /// <summary>Hand-made items over the first <paramref name="ms"/> vs automatic raw items.</summary>
        static (long hand, long auto) FirstMinutes(PlaythroughBot bot, long ms)
        {
            long h = 0, a = 0;
            foreach (var w in bot.Share) if (w.startMs < ms) { h += w.hand; a += w.auto; }
            return (h, a);
        }

        /// <summary>The ADR 0004 shape of a real-balance game: hands first, machines 5×+ by mid-game, the machines were bought.</summary>
        static void AssertIdleHybridShape(PlaythroughBot bot)
        {
            var (h, a) = FirstMinutes(bot, 20 * Min);
            Assert.Greater(h, a, "hand work dominates the first 20 minutes");
            double mid = bot.AutoRatio(0.4, 0.8);
            // The empty start (owner 2026-10-13) dropped this to 3.8x: Mine rocks gave 3 stone + 1 clay, nothing hauled the clay
            // away, Mine Automation paused on 120 loose clay and stone went back to hand work. Rebalance 2026-11-04: Mine rock
            // clay 1 -> 0-1 gives 6.2-9.1x (human seeds 777, 1, 2); floor back to the ADR 0004 target of 5.
            Assert.GreaterOrEqual(mid, 5.0, "by mid-run automated production is ≥ 5× hand production");
            Assert.LessOrEqual(mid, 12.0, "…but hand work still matters mid-run (target 5–10×)");
            var tl = bot.Timeline.Select(t => t.what).ToList();
            Assert.GreaterOrEqual(tl.Count(t => t.Contains("/automation")), 3, "bought Automation (several Islands / levels)");
            Assert.IsTrue(tl.Exists(t => t.Contains("first herb_garden built")), "built a generator building");
            Assert.IsTrue(bot.Investments.Exists(t => t.Contains("disciple #3")), "filled a pavilion with disciples");
        }

        [Test]
        public void Playthrough_TestMode_ReachesTheEnding()
        {
            // TEST mode (dev toggle) smoke run: short, exercises every quest / island / building path
            var bot = Play(12345, testMode: true, human: false);
            AssertCompleted(bot);
            Assert.Less(bot.EndedAt, 1 * Hour, "TEST mode stays a quick dev run");
            var tl = bot.Timeline.Select(t => t.what).ToList();
            var cfg = SimTestUtil.LoadConfig();
            foreach (var q in cfg.quests) Assert.Contains("quest claimed: " + q.id, tl, "quest " + q.id);
            foreach (var r in cfg.regions) if (r.key != "center") Assert.Contains("island unlocked: " + r.key, tl, "island " + r.key);
            for (int st = 1; st < cfg.dragonStages.Count; st++) Assert.Contains("dragon stage " + st, tl);
            Assert.IsTrue(tl.Exists(t => t.StartsWith("disciple recruited")), "disciple recruited");
            Assert.IsTrue(tl.Exists(t => t.StartsWith("dragon blessing")), "pill fed to the dragon");
            Assert.IsTrue(tl.Exists(t => t.StartsWith("altar upgrade")), "altar upgrade bought");
        }

        [Test, Timeout(600000)]
        public void Playthrough_RealBalance_HumanPaced_EndingIn2h30To3h30()
        {
            var bot = Play(777, testMode: false, human: true);
            AssertCompleted(bot);
            // ADR 0007 Phase 4: 11 Islands, the band moves to 2:30–3:30 (seed 777: 3:12)
            Assert.GreaterOrEqual(bot.EndedAt, 2.5 * Hour, "a typical game reaches the ending in 2:30–3:30");
            Assert.LessOrEqual(bot.EndedAt, 3.5 * Hour, "a typical game reaches the ending in 2:30–3:30");
            AssertIdleHybridShape(bot);
            AssertFulfilledRequests(bot);
            AssertIslandGaps(bot);
        }

        /// <summary>ADR 0007: every Island opens 8–30 min after the one before it (the first one: after the start).</summary>
        static void AssertIslandGaps(PlaythroughBot bot)
        {
            long prev = 0;
            var opened = bot.Timeline.Where(t => t.what.StartsWith("island unlocked: ")).ToList();
            Assert.AreEqual(SimTestUtil.LoadDataConfig().ShrineOrder.Count, opened.Count, "every Island opened");
            foreach (var (ms, what) in opened)
            {
                long gap = ms - prev;
                Assert.That(gap, Is.InRange(8 * Min, 30 * Min), what + " gap " + PlaythroughBot.Fmt(gap));
                prev = ms;
            }
        }

        /// <summary>ADR 0007 Phase 3: the bot fulfils its planned requests (Island automation, carry + storage, the gate cut).</summary>
        static void AssertFulfilledRequests(PlaythroughBot bot)
        {
            var tl = bot.Timeline.Select(t => t.what).ToList();
            Assert.GreaterOrEqual(tl.Count(t => t.StartsWith("request fulfilled: ")), 5, "fulfilled several requests");
            Assert.IsTrue(tl.Exists(t => t.StartsWith("request fulfilled: jiang_auto")), "Island automation from a request");
        }

        [TestCase(1UL), TestCase(2UL), Category("Slow"), Timeout(600000)]   // 1-3 min each in the Editor
        public void Playthrough_RealBalance_HumanPaced_OtherSeeds_EndingIn2h30To3h30(ulong seed)
        {
            var bot = Play(seed, testMode: false, human: true);
            AssertCompleted(bot);
            Assert.GreaterOrEqual(bot.EndedAt, 2.5 * Hour);
            Assert.LessOrEqual(bot.EndedAt, 3.5 * Hour);
            AssertIdleHybridShape(bot);
            AssertFulfilledRequests(bot);
        }

        [Test, Category("Slow"), Timeout(600000)]
        public void Playthrough_RealBalance_NoRequests_StillReachesTheEnding()
        {
            // requests are optional (ADR 0007 §4): a player who never feeds an NPC still ascends
            var bot = Play(777, testMode: false, human: true, requests: false);
            AssertCompleted(bot);
            Assert.IsFalse(bot.Timeline.Any(t => t.what.StartsWith("request fulfilled")));
            Assert.LessOrEqual(bot.EndedAt, 4.25 * Hour, "ADR 0007 Phase 4: under 4:15 without requests");
        }

        [Test, Category("Slow"), Timeout(600000)]   // ~3–4 min in the Editor with 11 Islands; filter out with the Slow category
        public void Playthrough_RealBalance_Expert_EndingAtLeast90Minutes()
        {
            var bot = Play(12345, testMode: false, human: false);
            AssertCompleted(bot);
            Assert.GreaterOrEqual(bot.EndedAt, 90 * Min, "even optimal play needs ≥ 1.5 h");
            Assert.LessOrEqual(bot.EndedAt, 3.5 * Hour);
        }

        [Test, Category("Slow"), Timeout(600000)]   // ~3 min in the Editor with 11 Islands (two runs); filter out with the Slow category
        public void Playthrough_IsDeterministic()
        {
            var a = Play(99, testMode: true, human: true);
            var b = Play(99, testMode: true, human: true);
            CollectionAssert.AreEqual(a.Timeline, b.Timeline);
            Assert.AreEqual(a.Ticks, b.Ticks);
        }
    }
}
