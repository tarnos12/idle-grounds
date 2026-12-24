using System.Collections.Generic;
using IdleGrounds.Sim;
using TMPro;
using UnityEngine;

namespace IdleGrounds.Game
{
    /// <summary>
    /// The Sky-Bridge Shrine (ADR 0007 §1): the next Island's remaining Tribute ("Mine: 12 wood …") as a gold
    /// row, like the Dragon's tribute pill (under the footprint with real art bld_sky_shrine; placeholder:
    /// icon + "Sky-Bridge Shrine" + the row). Once every Island is open: "All Islands open". Right-click feeds
    /// the hand (BuildingSystem → ShrineSystem.Feed); left-click opens the <see cref="ShrinePanelView"/>.
    /// </summary>
    public class ShrineFaceView : BuildingFace
    {
        [SerializeField] SpriteRenderer icon;
        [SerializeField] TextMeshPro title;
        [SerializeField] TextMeshPro sub;
        [SerializeField] IconRow tributeRow;

        readonly List<IconRow.Entry> entries = new List<IconRow.Entry>();
        readonly ItemCounts cost = new ItemCounts(), paid = new ItemCounts();
        SpriteRenderer pill;
        string lastNext = "?";

        /// <summary>The Island whose Tribute the face shows (null = all open). Tests.</summary>
        public string ShownIsland { get; private set; }
        public int ShownEntries => entries.Count;

        public override void Layout(BuildingView v)
        {
            icon.transform.localPosition = v.L(0.5f, 0.34f);
            title.transform.localPosition = v.L(0.5f, 0.62f);
            title.rectTransform.sizeDelta = new Vector2(v.W, ViewKit.U(22f));
            ViewKit.Font(title, 16f);
            sub.transform.localPosition = v.L(0.5f, 0.84f);
            sub.rectTransform.sizeDelta = new Vector2(v.W, ViewKit.U(16f));
            ViewKit.Font(sub, 12f);
            tributeRow.transform.localPosition = v.L(0.5f, 0.84f);
            if (v.RealArt)
            {
                // real art is the body: the Tribute line is a compact pill under the footprint (as the Dragon's)
                ViewKit.Show(icon, false); ViewKit.Show(title, false);
                var pos = new Vector3(v.W * 0.5f, -v.H - ViewKit.U(10f), 0f);
                tributeRow.transform.localPosition = pos;
                sub.transform.localPosition = pos;
                if (pill == null)
                {
                    var go = new GameObject("TributePill");
                    go.transform.SetParent(transform, false);
                    pill = go.AddComponent<SpriteRenderer>();
                    pill.sprite = v.Panel.sprite;
                    pill.sortingLayerID = v.Panel.sortingLayerID;
                    pill.sortingOrder = v.Panel.sortingOrder + 1;
                    pill.color = new Color(0.06f, 0.12f, 0.11f, 0.82f);
                }
                pill.transform.localPosition = pos;
                pill.transform.localScale = new Vector3(Mathf.Max(1f, v.W * 0.85f), ViewKit.U(16f), 1f);
            }
            else
            {
                ViewKit.Fit(icon, v.Sync.Sprites.Building(v.Building.type), 56f);
                title.text = "Sky-Bridge Shrine";
                title.color = UiPalette.Hex("#5eead4");
            }
            lastNext = "?";
        }

        public override void Refresh(BuildingView v)
        {
            var sim = v.Sync.Sim;
            string next = sim.NextIsland();
            ShownIsland = next;
            if (next != lastNext)
            {
                lastNext = next;
                if (!v.RealArt) v.Border.Set(v.W, v.H, v.BorderUnits, next == null ? UiPalette.Gold : UiPalette.Hex("#5eead4"), false);
                ViewKit.Show(tributeRow, next != null);
                ViewKit.Show(sub, next == null);
                ViewKit.Show(pill, next != null);
                sub.text = "All Islands open";
                sub.color = UiPalette.Gold;
            }
            if (next == null) { entries.Clear(); return; }
            entries.Clear();
            if (sim.AreaUnlockCost(next, cost))
            {
                sim.UnlockPaid(next, paid);
                foreach (var n in cost)
                {
                    int left = n.qty - paid.Get(n.item);
                    if (left > 0) entries.Add(new IconRow.Entry(n.item, left));
                }
            }
            string name = sim.Config.Region(next)?.name ?? next;
            tributeRow.Set(entries, 15f, UiPalette.Gold, v.Sync.Sprites, name + ":", v.W * 1.6f);
            if (pill != null)
            {
                float w = Mathf.Max(v.W * 0.85f, tributeRow.Width + ViewKit.U(12f));
                if (!Mathf.Approximately(pill.transform.localScale.x, w)) pill.transform.localScale = new Vector3(w, ViewKit.U(16f), 1f);
            }
        }
    }
}
