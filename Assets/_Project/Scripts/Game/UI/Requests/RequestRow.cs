using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IdleGrounds.Game
{
    /// <summary>One request card in the <see cref="RequestPanelView"/>: reward icon, "name / have-need per item / reward /
    /// wait reason", and the Pick button (the card right-click feeding goes to first).</summary>
    public class RequestRow : MonoBehaviour
    {
        public const int Open = 0, Picked = 1, Done = 2;

        public Image background;
        public Image icon;
        public TextMeshProUGUI label;
        public Button pickButton;
        public TextMeshProUGUI pickLabel;
        public string RequestId { get; set; }
        public int State { get; set; }
        public bool Waiting { get; set; }
    }
}
