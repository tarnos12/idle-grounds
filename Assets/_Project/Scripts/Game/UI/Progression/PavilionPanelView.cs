using System.Text;
using IdleGrounds.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IdleGrounds.Game
{
    /// <summary>
    /// Meditation Pavilion roster strip (ui-input-render §4.5, ui.js renderRoster): left-click a built
    /// pavilion → "Meditation Pavilion", "Disciples d/cap  buns/foodCap", hint "Each cultivates X while
    /// fed Y (feed by hand or wisp).", and "Recruit" costing one recruit item (Robe) from the hand —
    /// disabled with the reason (<see cref="Simulation.RecruitReason"/>: "Pavilion is full" /
    /// "Carry a Robe to recruit"). One building panel at a time (BuildController).
    /// </summary>
    public class PavilionPanelView : MonoBehaviour
    {
        [SerializeField] GameRunner runner;
        [SerializeField] GameObject panel;
        [SerializeField] Image icon;
        [SerializeField] TextMeshProUGUI titleText;
        [SerializeField] TextMeshProUGUI disciplesText;
        [SerializeField] Image foodIcon;
        [SerializeField] TextMeshProUGUI foodText;
        [SerializeField] TextMeshProUGUI hintText;
        [SerializeField] Button recruitButton;
        [SerializeField] TextMeshProUGUI recruitLabel;
        [SerializeField] Image recruitItemIcon;
        [SerializeField] TextMeshProUGUI reasonText;
        [SerializeField] Button closeButton;

        SpriteCache sprites;
        public bool IsOpen => panel != null && panel.activeSelf;
        public string Area { get; private set; }
        public int BuildingId { get; private set; }
        public string Reason { get; private set; }
        public bool RecruitEnabled => recruitButton != null && recruitButton.interactable;

        Simulation Sim => runner.Sim;
        Building Pavilion => runner.State.Area(Area)?.BuildingById(BuildingId);

        void Awake()
        {
            if (runner == null) runner = GameRunner.Instance;
            if (panel != null) panel.SetActive(false);
            if (recruitButton != null) recruitButton.onClick.AddListener(() => Recruit());
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (panel != null)
            {
                anchor = BuildingPanelAnchor.Attach(panel, PanelWidth);
                anchor.OnLeftScreen = Close;
                SplitHeader();
                // beside the building the panel is narrower than the old bottom dock: the reason line wraps under the Recruit button
                if (reasonText != null && recruitButton != null && reasonText.transform.parent == recruitButton.transform.parent)
                {
                    var row = reasonText.transform.parent;
                    var h = row.GetComponent<HorizontalLayoutGroup>();
                    if (h != null)
                    {
                        DestroyImmediate(h);
                        var v = row.gameObject.AddComponent<VerticalLayoutGroup>();
                        v.spacing = 6f; v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = false; v.childForceExpandHeight = false;
                        v.childAlignment = TextAnchor.UpperLeft;
                    }
                    var le = reasonText.GetComponent<LayoutElement>();
                    if (le != null) le.preferredWidth = PanelWidth - 60f;
                    reasonText.textWrappingMode = TMPro.TextWrappingModes.Normal;
                }
                if (hintText != null) hintText.textWrappingMode = TMPro.TextWrappingModes.Normal;
            }
        }

        /// <summary>Title + close stay on the first line; "Disciples d/cap" and the food count move to a second line. On one line the six items
        /// (about 800 units) overprinted each other in every Text font once the panel sat beside the building (UI QA fonts #3).</summary>
        void SplitHeader()
        {
            if (titleText == null || disciplesText == null) return;
            var head = titleText.transform.parent as RectTransform;
            if (head == null || head.parent == null || head.Find("Stats") != null) return;
            var stats = new GameObject("Stats", typeof(RectTransform)).GetComponent<RectTransform>();
            stats.SetParent(head.parent, false);
            stats.SetSiblingIndex(head.GetSiblingIndex() + 1);
            var src = head.GetComponent<HorizontalLayoutGroup>();
            var h = stats.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.spacing = src != null ? src.spacing : 14f;
            h.childAlignment = TextAnchor.MiddleLeft;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;
            var gap = head.Find("Gap");
            if (gap != null) Destroy(gap.gameObject);
            foreach (var n in new[] { "DiscipleIcon", "Disciples", "Gap2", "FoodIcon", "Food" }) { var c = head.Find(n); if (c != null) c.SetParent(stats, false); }
            titleText.overflowMode = TMPro.TextOverflowModes.Ellipsis;
        }

        /// <summary>Panel width (canvas units) beside the pavilion (owner pick vp_panels).</summary>
        public const float PanelWidth = 640f;
        BuildingPanelAnchor anchor;
        public BuildingPanelAnchor Anchor => anchor;

        public void Open(string area, Building b)
        {
            if (b == null || !b.built) return;
            sprites ??= new SpriteCache(runner.Database, null);
            Area = area; BuildingId = b.id;
            panel.SetActive(true);
            if (anchor != null) anchor.Bind(area, b.id);
            var def = runner.Config.Building(b.type);
            icon.sprite = sprites.BuildingSmall(b.type);
            titleText.text = def != null ? def.name : b.type;
            Refresh();
        }

        public void Close() { if (panel != null) panel.SetActive(false); }

        public bool Recruit()
        {
            if (!IsOpen) return false;
            bool ok = Sim.RecruitDisciple(Area, BuildingId);
            Refresh();
            return ok;
        }

        string ItemName(string it) => runner.Config.Item(it)?.name ?? it;

        void LateUpdate()
        {
            if (!IsOpen || runner == null || runner.Sim == null) return;
            var b = Pavilion;
            if (b == null || !b.built) { Close(); return; }
            if (Time.unscaledTime >= nextRefreshAt) Refresh();     // strings + recruit check: 5 Hz (and on open / recruit)
        }

        float nextRefreshAt;
        string hintFor;

        void Refresh()
        {
            var b = Pavilion;
            if (b == null) return;
            nextRefreshAt = Time.unscaledTime + 0.2f;
            var r = runner.Config.Building(b.type).roster;
            int cap = Sim.RosterCap(b);
            int foodCap = r.foodCap > 0 ? r.foodCap : 20;
            ViewKit.SetText(disciplesText, "Disciples " + b.disciples + "/" + cap);
            if (foodIcon != null) foodIcon.sprite = sprites.Item(r.food ?? "spirit_buns");
            ViewKit.SetText(foodText, b.buns + "/" + foodCap);
            if (foodText != null) foodText.color = b.buns > 0 ? UiPalette.Text : UiPalette.Danger;
            if (hintFor != b.type)
            {
                hintFor = b.type;
                var sb = new StringBuilder("Each cultivates ").Append(ItemName(r.produce)).Append(" while fed ");
                for (int i = 0; i < r.foodValues.Count; i++) { if (i > 0) sb.Append(" / "); sb.Append(ItemName(r.foodValues[i].item)); }
                if (r.foodValues.Count == 0) sb.Append(ItemName(r.food));
                sb.Append(" (feed by hand or wisp).");
                ViewKit.SetText(hintText, UiText.StripEmoji(sb.ToString()));
            }
            if (recruitItemIcon != null) recruitItemIcon.sprite = sprites.Item(r.recruit);
            ViewKit.SetText(recruitLabel, "Recruit (1 " + ItemName(r.recruit) + ")");
            string why = Sim.RecruitReason(Area, BuildingId);
            Reason = why == null ? null : why == "Full" ? "Pavilion is full" : why.StartsWith("Needs") ? "Carry a " + ItemName(r.recruit) + " to recruit" : why;
            recruitButton.interactable = why == null;
            ViewKit.SetText(reasonText, Reason ?? "");
        }
    }
}
