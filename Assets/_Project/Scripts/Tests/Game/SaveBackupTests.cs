using System.IO;
using IdleGrounds.Sim;
using NUnit.Framework;

namespace IdleGrounds.Game.Tests
{
    /// <summary>ADR 0008: the save file from before schema 6 is copied before the first new save, and never lost.</summary>
    public class SaveBackupTests
    {
        string dir, path;

        [SetUp]
        public void SetUp()
        {
            dir = Path.Combine(Path.GetTempPath(), "ig-save-backup-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            path = Path.Combine(dir, SaveService.FileName);
        }

        [TearDown]
        public void TearDown() => Directory.Delete(dir, true);

        static string Save(int schema, string more = "") => "{\"schemaVersion\":" + schema + ",\"areas\":[],\"world\":{}" + more + "}";
        string[] Files() { var f = Directory.GetFiles(dir); for (int i = 0; i < f.Length; i++) f[i] = Path.GetFileName(f[i]); System.Array.Sort(f, System.StringComparer.Ordinal); return f; }

        [Test]
        public void NoFile_OrCurrentSchema_NeedsNoCopy()
        {
            Assert.IsNull(SaveBackup.KeepOldSchema(path));
            File.WriteAllText(path, Save(GameState.SchemaVersion));
            Assert.IsNull(SaveBackup.KeepOldSchema(path));
            Assert.AreEqual(1, Files().Length);
        }

        [Test]
        public void OldSave_IsCopiedByteForByte_Once_AndLaterSavesLeaveItAlone()
        {
            string old = Save(5, ",\"note\":\"\u6cb3\"");
            File.WriteAllText(path, old);
            string copy = SaveBackup.KeepOldSchema(path);
            Assert.AreEqual(path + ".v5-backup", copy);
            CollectionAssert.AreEqual(File.ReadAllBytes(path), File.ReadAllBytes(copy));
            Assert.IsNull(SaveBackup.KeepOldSchema(path), "the game stopped before the first new save: the same copy is enough");
            for (int i = 0; i < 3; i++)
            {
                SaveService.WriteAtomic(path, Save(GameState.SchemaVersion, ",\"n\":" + i));
                Assert.IsNull(SaveBackup.KeepOldSchema(path));
            }
            Assert.AreEqual(old, File.ReadAllText(copy));
            Assert.AreEqual(2, Files().Length);
        }

        [Test]
        public void AnotherOldSave_GetsItsOwnCopy()
        {
            File.WriteAllText(path, Save(5)); SaveBackup.KeepOldSchema(path);
            File.WriteAllText(path, Save(5, ",\"other\":1"));
            Assert.AreEqual(path + ".v5-backup-2", SaveBackup.KeepOldSchema(path));
            File.WriteAllText(path, Save(3));
            Assert.AreEqual(path + ".v3-backup", SaveBackup.KeepOldSchema(path));
            Assert.AreEqual(Save(5), File.ReadAllText(path + ".v5-backup"));
            File.WriteAllText(path, "{broken");
            Assert.AreEqual(path + ".v0-backup", SaveBackup.KeepOldSchema(path), "not readable: kept all the same");
        }

        [Test]
        public void CopyFails_Throws_AndTheOldSaveIsUntouched()
        {
            string old = Save(5);
            File.WriteAllText(path, old);
            Directory.CreateDirectory(path + ".v5-backup.tmp");      // the copy cannot be written
            Assert.Catch(() => SaveBackup.KeepOldSchema(path));
            Assert.AreEqual(old, File.ReadAllText(path));
            Assert.IsFalse(File.Exists(path + ".v5-backup"));
        }

        /// <summary>The whole way through SaveService: load a v5 file, save, reload; and with the copy failing nothing is written.</summary>
        [Test]
        public void SaveService_FirstSave_KeepsTheV5File_OrRefusesToWrite()
        {
            string was = System.Environment.GetEnvironmentVariable("IDLEGROUNDS_SAVE_DIR");
            var go = new UnityEngine.GameObject("SaveServiceTest"); go.SetActive(false);
            try
            {
                System.Environment.SetEnvironmentVariable("IDLEGROUNDS_SAVE_DIR", dir);
                string root = Path.GetDirectoryName(UnityEngine.Application.dataPath);
                string v5 = File.ReadAllText(Path.Combine(root, "tools/simtests/fixtures/save-v5-grid93-finished-game.json"));
                File.WriteAllText(path, v5);
                var cfg = GameConfigJson.Load(File.ReadAllText("Assets/_Project/Data/Source/game-data.json"));
                var s = SaveService.LoadOrNull(cfg, 20_000_000);
                Assert.IsNotNull(s, SaveService.LastLoadNote);
                Assert.AreEqual(v5, File.ReadAllText(path), "loading changes nothing on disk");

                var runner = go.AddComponent<GameRunner>();
                typeof(GameRunner).GetProperty("Sim").SetValue(runner, new Simulation(cfg, s, new ManualClock(20_000_000), new XorShiftRng(1)));
                var svc = go.AddComponent<SaveService>();
                typeof(SaveService).GetField("runner", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(svc, runner);

                Directory.CreateDirectory(path + ".v5-backup.tmp");
                UnityEngine.TestTools.LogAssert.Expect(UnityEngine.LogType.Exception, new System.Text.RegularExpressions.Regex(".*"));
                Assert.IsFalse(svc.Save(), "no copy, no write");
                Assert.IsNotNull(svc.LastError);
                Assert.AreEqual(v5, File.ReadAllText(path));

                Directory.Delete(path + ".v5-backup.tmp");
                Assert.IsTrue(svc.Save(), svc.LastError);
                Assert.IsTrue(svc.Save());
                Assert.AreEqual(v5, File.ReadAllText(path + ".v5-backup"));
                Assert.AreEqual(GameState.SchemaVersion, SaveCodec.PeekSchema(File.ReadAllText(path)));
                Assert.IsNotNull(SaveService.LoadOrNull(cfg, 20_000_000));
            }
            finally
            {
                System.Environment.SetEnvironmentVariable("IDLEGROUNDS_SAVE_DIR", was);
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
    }
}
