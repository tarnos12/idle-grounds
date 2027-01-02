using System.Collections.Generic;
using System.Text;
using IdleGrounds.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace IdleGrounds.Game
{
    /// <summary>
    /// Request panel (ADR 0007 §4): left-click a requester NPC → portrait, name + role, the NPC's line, and the three
    /// request cards, all open at once: have/need per item (installments are kept per card), the reward (a building it
    /// reveals or a utility), why a card waits (an item from a locked Island), and a Pick button — right-click feeding
    /// goes to the picked card first, else to the first open card that takes the item. Finished cards are ticked.
    /// Requests are optional. Anchored beside the NPC like every building panel (owner pick vp_panels).
    /// </summary>
    public class RequestPanelView : MonoBehaviour
    {
        [SerializeField] GameRunner runner;
        [SerializeField] GameObject panel;
        [SerializeField] Image portrait;
        [SerializeField] TextMeshProUGUI titleText;
        [SerializeField] TextMeshProUGUI lineText;
        [SerializeField] TextMeshProUGUI hintText;
        [SerializeField] RectTransform rowsRoot;
        [SerializeField] RequestRow rowTemplate;
        [SerializeField] Button closeButton;

        readonly List<RequestRow> rows = new List<RequestRow>();
        readonly ItemCounts need = new ItemCounts(), paid = new ItemCounts();
        readonly StringBuilder sb = new StringBuilder();
        SpriteCache sprites;
        long sig = long.MinValue;

        public bool IsOpen => panel != null && panel.activeSelf;
        public string Area { get; private set; }
        public int BuildingId { get; private set; }
        public string Npc { get; private set; }
        public IReadOnlyList<RequestRow> Rows => rows;
        public string Hint => hintText != null ? hintText.text : null;

        public const float PanelWidth = 760f;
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
            var d = Sim.Requests.Of(b);
            if (d == null) return;
            sprites ??= new SpriteCache(runner.Database, null);
            Area = area; BuildingId = b.id; Npc = d.id; sig = long.MinValue;
            panel.SetActive(true);
            if (anchor != null) anchor.Bind(area, b.id);
            if (portrait != null)
            {
                var p = sprites.Ui("npc_" + d.id + "_portrait") ?? sprites.Building(b.type);
                portrait.sprite = p; portrait.enabled = p != null;
            }
            ViewKit.SetText(titleText, d.name + (string.IsNullOrEmpty(d.role) ? "" : "  <size=75%><color=#94a3b8>" + d.role + "</color></size>"));
            ViewKit.SetText(lineText, string.IsNullOrEmpty(d.line) ? "" : "\u201C" + d.line + "\u201D");
            ViewKit.SetText(hintText, "Right-click " + d.name + " with the items: the picked card first. Installments are kept. Requests are optional.");
            Refresh();
        }

        public void Close() { if (panel != null) panel.SetActive(false); }

        /// <summary>Pick request <paramref name="id"/> (the Pick button). Tests + shots.</summary>
        public void PickRequest(string id) { if (Sim.Requests.Pick(id)) { sig = long.MinValue; Refresh(); } }

        void LateUpdate()
        {
            if (!IsOpen || runner == null || runner.Sim == null) return;
            var b = runner.State.Area(Area)?.BuildingById(BuildingId);
            if (b == null || !b.built) { Close(); return; }
            Refresh();
        }

        long Signature(RequesterDef d)
        {
            var R = Sim.Requests;
            long key = 17;
            string picked = R.Picked(d.id);
            foreach (var q in d.requests)
            {
                key = key * 31 + (R.IsDone(q.id) ? 1 : 2) + (q.id == picked ? 4 : 0) + (R.IsWaiting(q) ? 8 : 0);
                R.Paid(q.id, paid);
                foreach (var e in paid) key = key * 31 + e.item.GetHashCode() * 7 + e.qty;
            }
            return key;
        }

        void Refresh()
        {
            var d = runner.Config.Requester(Npc);
            if (d == null) { Close(); return; }
            long key = Signature(d);
            if (key == sig && rows.Count == d.requests.Count) return;
            sig = key;

            var R = Sim.Requests;
            string picked = R.Picked(d.id);
            while (rows.Count < d.requests.Count)
            {
                var r = Instantiate(rowTemplate, rowsRoot);
                r.gameObject.SetActive(true);
                if (r.pickButton != null) { var row = r; r.pickButton.onClick.AddListener(() => PickRequest(row.RequestId)); }
                rows.Add(r);
            }
            for (int i = 0; i < rows.Count; i++) rows[i].gameObject.SetActive(i < d.requests.Count);
            for (int i = 0; i < d.requests.Count; i++)
            {
                var q = d.requests[i];
                var r = rows[i];
                r.name = "Request_" + q.id;
                r.RequestId = q.id;
                bool done = R.IsDone(q.id);
                r.State = done ? RequestRow.Done : q.id == picked ? RequestRow.Picked : RequestRow.Open;
                r.Waiting = !done && R.IsWaiting(q);
                if (r.icon != null)
                {
                    Sprite ic = null;
                    if (q.reward.reveal.Count > 0) ic = sprites.BuildingSmall(q.reward.reveal[0]);
                    ic ??= sprites.Ui(done ? "ui_request_done" : "ui_request");
                    r.icon.sprite = ic; r.icon.enabled = ic != null;
                    r.icon.color = done ? new Color(1f, 1f, 1f, 0.5f) : Color.white;
                }
                if (r.background != null)
                    r.background.color = r.State == RequestRow.Picked ? UiPalette.Hex("#134e4a") : done ? UiPalette.Bg2 : UiPalette.Panel;

                sb.Clear();
                sb.Append("<b>").Append(q.name).Append("</b>");
                if (done) sb.Append("  <color=#86efac>done</color>");
                sb.Append('\n');
                if (!done)
                {
                    R.Needs(q.id, need);
                    R.Paid(q.id, paid);
                    foreach (var n in need)
                    {
                        int have = paid.Get(n.item);
                        sb.Append("<sprite name=\"item_").Append(n.item).Append("\">");
                        sb.Append(have >= n.qty ? "<color=#86efac>" : "<color=#fbbf24>").Append(have).Append('/').Append(n.qty).Append("</color>  ");
                    }
                    sb.Append('\n');
                }
                sb.Append("<size=85%><color=#b9c4d2>").Append(string.IsNullOrEmpty(q.desc) ? "" : q.desc).Append("</color></size>");
                if (r.Waiting) sb.Append("\n<size=85%><color=#f59e0b>Waits: ").Append(R.WaitReason(q.id)).Append("</color></size>");
                if (r.label != null) { r.label.text = sb.ToString(); r.label.alpha = done ? 0.6f : 1f; }
                if (r.pickButton != null)
                {
                    r.pickButton.gameObject.SetActive(!done);
                    r.pickButton.interactable = r.State == RequestRow.Open;
                }
                ViewKit.SetText(r.pickLabel, r.State == RequestRow.Picked ? "Picked" : "Pick");
            }
        }
    }
}
