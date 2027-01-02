using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using IdleGrounds.Game;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace IdleGrounds.PlayMode.Tests
{
    /// <summary>
    /// Opens the panels that compose item icons into text (Shrine, every Request panel) on a fresh run and checks that no text
    /// in the built UI names a sprite TMP cannot resolve (it would print the raw tag). The real save is put back afterwards.
    /// </summary>
    public class TextSpritePlayModeTests
    {
        byte[] saved, savedTmp;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            string p = SaveService.SavePath;
            saved = File.Exists(p) ? File.ReadAllBytes(p) : null;
            savedTmp = File.Exists(p + ".tmp") ? File.ReadAllBytes(p + ".tmp") : null;
            File.Delete(p); File.Delete(p + ".tmp");
            var op = SceneManager.LoadSceneAsync("Game", LoadSceneMode.Single);
            while (!op.isDone) yield return null;
            for (int i = 0; i < 3; i++) yield return null;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (SaveService.Instance != null) Object.Destroy(SaveService.Instance.gameObject);
            if (GameRunner.Instance != null) Object.Destroy(GameRunner.Instance.gameObject);
            yield return null;
            string p = SaveService.SavePath;
            File.Delete(p); File.Delete(p + ".tmp");
            if (saved != null) File.WriteAllBytes(p, saved);
            if (savedTmp != null) File.WriteAllBytes(p + ".tmp", savedTmp);
        }

        static readonly Regex Tag = new Regex("<sprite name=\"([^\"]*)\"");

        static int Check(string where, List<string> bad)
        {
            int tags = 0;
            foreach (var t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                foreach (Match m in Tag.Matches(t.text ?? ""))
                {
                    tags++;
                    var asset = t.spriteAsset != null ? t.spriteAsset : TMP_Settings.defaultSpriteAsset;
                    var hit = TMP_SpriteAsset.SearchForSpriteByHashCode(asset, TMP_TextUtilities.GetHashCode(m.Groups[1].Value), true, out int i);
                    if (hit == null || i < 0) bad.Add(where + "/" + t.name + ": " + m.Groups[1].Value);
                }
                if (!t.isActiveAndEnabled) continue;
                t.ForceMeshUpdate();
                if (t.GetParsedText().Contains("<sprite")) bad.Add(where + "/" + t.name + ": raw tag shown");
            }
            return tags;
        }

        [UnityTest, Timeout(60000)]
        public IEnumerator BuiltPanels_HaveNoUnresolvedSpriteNames()
        {
            var runner = GameRunner.Instance;
            var build = Object.FindFirstObjectByType<BuildController>();
            var bad = new List<string>();
            var shrine = runner.Sim.Shrine;

            build.OpenShrinePanel(shrine.Area, shrine.Building());
            yield return null; yield return null;
            Assert.Greater(Check("shrine", bad), 0, "the Shrine panel composes item icons");

            Assert.IsNotEmpty(runner.Config.balance.requesters);
            foreach (var d in runner.Config.balance.requesters)
            {
                var npc = runner.Sim.Requests.NpcBuilding(d.id);
                Assert.IsNotNull(npc, "NPC building of " + d.id);
                build.OpenRequestPanel(d.area, npc);
                yield return null; yield return null;
                Assert.Greater(Check(d.id, bad), 0, "request panel of " + d.id);
            }
            Assert.IsEmpty(bad, string.Join("\n", bad));
        }
    }
}
