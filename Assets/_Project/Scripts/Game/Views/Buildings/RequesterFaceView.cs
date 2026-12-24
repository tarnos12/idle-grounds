using IdleGrounds.Sim;
using TMPro;
using UnityEngine;

namespace IdleGrounds.Game
{
    /// <summary>
    /// A requester NPC (ADR 0007 §4) standing on its Island: the NPC art idles all the time (the delivered idle strip, or
    /// the code animation of code-anim.json over the still), a request marker (ui_request_marker, 4 frames) bobs over the
    /// head while a request can be fulfilled now, and the name sits under the feet (gold while a request is ready).
    /// Placeholder without art: icon + name. Right-click feeds the hand (BuildingSystem → RequesterSystem.Feed);
    /// left-click opens the <see cref="RequestPanelView"/>.
    /// </summary>
    public class RequesterFaceView : BuildingFace
    {
        [SerializeField] SpriteRenderer icon;
        [SerializeField] SpriteRenderer marker;
        [SerializeField] TextMeshPro title;

        public const float MarkerFps = 4f;
        Sprite[] markerFrames;
        int lastReady = -1, lastOpen = -1;
        float markerBaseY;

        /// <summary>True while the marker shows (a request can be fulfilled now). Tests.</summary>
        public bool MarkerShown => marker != null && marker.gameObject.activeSelf;
        public string Npc { get; private set; }

        /// <summary>The NPC always idles (code-anim "play": "always").</summary>
        public override bool IsActive(BuildingView v) => true;

        public override void Layout(BuildingView v)
        {
            var d = v.Sync.Sim.Requests.Of(v.Building);
            Npc = d?.id;
            ViewKit.Font(title, 12f);
            title.text = d != null ? d.name : v.Building.type;
            title.rectTransform.sizeDelta = new Vector2(v.W * 2.5f, ViewKit.U(16f));
            ViewKit.Outline(title, 0.4f);
            if (v.RealArt)
            {
                ViewKit.Show(icon, false);
                title.transform.localPosition = new Vector3(v.W * 0.5f, -v.H - ViewKit.U(7f), 0f);
                markerBaseY = -v.H + v.ArtSize.y + ViewKit.U(3f);
            }
            else
            {
                ViewKit.Show(icon, true);
                ViewKit.Fit(icon, v.Sync.Sprites.Building(v.Building.type), 40f);
                icon.transform.localPosition = v.L(0.5f, 0.4f);
                title.transform.localPosition = v.L(0.5f, 0.85f);
                markerBaseY = ViewKit.U(8f);
            }
            markerFrames = v.Sync.Sprites.UiFrames("ui_request_marker");
            var still = markerFrames != null && markerFrames.Length > 0 ? markerFrames[0] : v.Sync.Sprites.Ui("ui_request");
            if (marker != null)
            {
                marker.sprite = still;
                float k = still != null ? ViewKit.NativeScale(still) : 1f;
                // the 16 px marker reads at 2x on the 64-texel NPCs
                marker.transform.localScale = new Vector3(k * 2f, k * 2f, 1f);
                marker.transform.localPosition = new Vector3(v.W * 0.5f, markerBaseY, 0f);
            }
            lastReady = lastOpen = -1;
        }

        static FxService fx;

        /// <summary>A request just finished: a gold "Request done!" floater over the NPC.</summary>
        void Celebrate(BuildingView v)
        {
            if (fx == null) fx = FindFirstObjectByType<FxService>();
            if (fx == null) return;
            var w = v.transform.position + new Vector3(v.W * 0.5f, -v.H + (v.RealArt ? v.ArtSize.y : v.H), 0f);
            fx.Floater(w, "Request done!", UiPalette.Gold);
        }

        public override void Refresh(BuildingView v)
        {
            if (Npc == null) return;
            var R = v.Sync.Sim.Requests;
            int ready = R.ReadyCount(Npc), open = R.OpenCount(Npc);
            if (ready != lastReady || open != lastOpen)
            {
                if (lastOpen > 0 && open < lastOpen) Celebrate(v);
                lastReady = ready; lastOpen = open;
                ViewKit.Show(marker, ready > 0 && marker != null && marker.sprite != null);
                ViewKit.Colour(title, ready > 0 ? UiPalette.Gold : open > 0 ? UiPalette.Text : UiPalette.Muted);
                if (!v.RealArt) v.Border.Set(v.W, v.H, v.BorderUnits, ready > 0 ? UiPalette.Gold : UiPalette.Line, false);
            }
            if (ready > 0 && marker != null)
            {
                float t = Time.unscaledTime;
                if (markerFrames != null && markerFrames.Length > 1)
                {
                    var s = markerFrames[(int)(t * MarkerFps) % markerFrames.Length];
                    if (marker.sprite != s) marker.sprite = s;
                }
                // a 1-texel bob (on the texel grid)
                float bob = ((int)(t * 2f) & 1) == 0 ? 0f : ViewKit.U(1f);
                var p = marker.transform.localPosition;
                if (!Mathf.Approximately(p.y, markerBaseY + bob)) marker.transform.localPosition = new Vector3(p.x, markerBaseY + bob, p.z);
            }
        }
    }
}
