using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IdleGrounds.Game
{
    /// <summary>One Island in the <see cref="ShrinePanelView"/>: icon + "2. Fishing  [item] 3/15 …" (open / next / later).</summary>
    public class ShrineRow : MonoBehaviour
    {
        public const int Open = 0, Next = 1, Later = 2;

        public Image background;
        public Image icon;
        public TextMeshProUGUI label;
        public string Island { get; set; }
        public int State { get; set; }
    }
}
