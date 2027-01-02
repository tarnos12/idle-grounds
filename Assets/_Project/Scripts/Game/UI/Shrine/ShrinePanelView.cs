using System.Collections.Generic;
using System.Text;
using IdleGrounds.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IdleGrounds.Game
{
    /// <summary>
    /// Sky-Bridge Shrine panel (ADR 0007 §1): left-click the Shrine → one row per Island in the fixed Tribute order:
    /// open Islands ticked, the next Island's card with every Tribute item as paid/need (gold), the later Islands
    /// greyed with their Tribute as a preview. The hint says how to pay (right-click the Shrine with the items, in
    /// installments). Anchored beside the building like every building panel (owner pick vp_panels).
    /// </summary>
    public class ShrinePanelView : MonoBehaviour
    {
        [SerializeField] GameRunner runner;
        [SerializeField] GameObject panel;
        [SerializeField] Image icon;
        [SerializeField] TextMeshProUGUI titleText;
        [SerializeField] TextMeshProUGUI hintText;
        [SerializeField] RectTransform rowsRoot;
        [SerializeField] ShrineRow rowTemplate;
        [SerializeField] Button closeButton;

        readonly List<ShrineRow> rows = new List<ShrineRow>();
        readonly ItemCounts cost = new ItemCounts(), paid = new ItemCounts();
        readonly StringBuilder sb = new StringBuilder();
        SpriteCache sprites;
        long sig = long.MinValue;

        public bool IsOpen => panel != null && panel.activeSelf;
        public string Area { get; private set; }
        public int BuildingId { get; private set; }
        public IReadOnlyList<ShrineRow> Rows => rows;
        public string Hint => hintText != null ? hintText.text : null;

        public const float PanelWidth = 720f;
        BuildingPanelAnchor anchor;
        public BuildingPanelAnchor Anchor => anchor;

        Simulation Sim => runner.Sim;

        void Awake()
        {
            if (runner == null) runner = GameRunner.Instance;
            if (panel != null) panel.SetActive(false);
            if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
            if (closeButton != null) closeButton.onClick.AddListener(Close);
            if (panel != null) { anchor = BuildingPanelAnchor.Attach(panel, PanelWidth); anchor.OnLeftScreen = Close; }
        }

        public void Open(string area, Building b)
        {
            if (b == null || !b.built) return;
            sprites ??= new SpriteCache(runner.Database, null);
            Area = area; BuildingId = b.id; sig = long.MinValue;
            panel.SetActive(true);
            if (anchor != null) anchor.Bind(area, b.id);
            var def = runner.Config.Building(b.type);
            if (icon != null) icon.sprite = sprites.BuildingSmall(b.type);
            ViewKit.SetText(titleText, def != null ? def.name : "Sky-Bridge Shrine");
            Refresh();
        }

        public void Close() { if (panel != null) panel.SetActive(false); }

        void LateUpdate()
        {
            if (!IsOpen || runner == null || runner.Sim == null) return;
            var b = runner.State.Area(Area)?.BuildingById(BuildingId);
            if (b == null || !b.built) { Close(); return; }
            Refresh();
        }

        string IslandName(string k) => runner.Config.Region(k)?.name ?? k;

        void Refresh()
        {
            var order = runner.Config.ShrineOrder;
            string next = Sim.NextIsland();
            long key = next != null ? next.GetHashCode() : 1;
            if (next != null && Sim.AreaUnlockCost(next, cost))
            {
                Sim.UnlockPaid(next, paid);
                foreach (var e in paid) key = key * 31 + e.item.GetHashCode() * 7 + e.qty;
            }
            if (key == sig && rows.Count == order.Count) return;
            sig = key;

            ViewKit.SetText(hintText, next == null
                ? "Every Island is open. The Sky Paths stay."
                : "Right-click the Shrine with the " + IslandName(next) + " Tribute. Installments count.");

            while (rows.Count < order.Count)
            {
                var r = Instantiate(rowTemplate, rowsRoot);
                r.gameObject.SetActive(true);
                rows.Add(r);
            }
            bool past = true;
            for (int i = 0; i < order.Count; i++)
            {
                string k = order[i];
                var r = rows[i];
                r.name = "Island_" + k;
                r.Island = k;
                bool open = runner.IsUnlocked(k);
                bool isNext = k == next;
                if (isNext) past = false;
                r.State = open ? ShrineRow.Open : isNext ? ShrineRow.Next : ShrineRow.Later;
                if (r.icon != null) { var ic = runner.Database.RegionIcon(k); r.icon.sprite = ic; r.icon.enabled = ic != null; r.icon.color = r.State == ShrineRow.Later ? new Color(1f, 1f, 1f, 0.4f) : Color.white; }
                if (r.background != null) r.background.color = isNext ? UiPalette.Hex("#134e4a") : UiPalette.Panel;
                sb.Clear();
                sb.Append(i + 1).Append(". ").Append(IslandName(k));
                if (open) sb.Append("  <color=#86efac>open</color>");
                else
                {
                    sb.Append("  ");
                    if (isNext) Sim.UnlockPaid(k, paid); else paid.Clear();
                    if (Sim.AreaUnlockCost(k, cost))
                        foreach (var n in cost)
                        {
                            sb.Append("<sprite name=\"item_").Append(n.item).Append("\">");
                            if (isNext) sb.Append(paid.Get(n.item)).Append('/');
                            sb.Append(n.qty).Append("  ");
                        }
                }
                if (r.label != null)
                {
                    r.label.text = sb.ToString();
                    r.label.color = isNext ? UiPalette.Gold : open || past ? UiPalette.Text : UiPalette.MutedSoft;
                    r.label.alpha = r.State == ShrineRow.Later ? 0.55f : 1f;
                }
            }
        }
    }
}
