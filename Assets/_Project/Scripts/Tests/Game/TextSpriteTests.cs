using System.IO;
using IdleGrounds.Sim;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace IdleGrounds.Game.Tests
{
    /// <summary>Inline item icons (&lt;sprite name="item_x"&gt;): every item of game-data.json must resolve to a text sprite.</summary>
    public class TextSpriteTests
    {
        [Test]
        public void EveryItemHasATextSprite()
        {
            var json = File.ReadAllText(Path.Combine(Application.dataPath, "_Project/Data/Source/game-data.json"));
            var items = GameConfigJson.Load(json).items;
            Assert.IsNotEmpty(items);
            var root = TMP_Settings.defaultSpriteAsset;
            Assert.IsNotNull(root, "TMP default sprite asset");
            var missing = new System.Collections.Generic.List<string>();
            foreach (var i in items)
            {
                var asset = TMP_SpriteAsset.SearchForSpriteByHashCode(root, TMP_TextUtilities.GetHashCode("item_" + i.key), true, out int index);
                if (asset == null || index < 0) missing.Add(i.key);
            }
            Assert.IsEmpty(missing, "items without a text sprite (run Idle Grounds/Art/Build TMP Item Sprite Asset): " + string.Join(", ", missing));
        }
    }
}
