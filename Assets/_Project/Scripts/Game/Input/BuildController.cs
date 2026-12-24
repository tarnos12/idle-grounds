using IdleGrounds.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace IdleGrounds.Game
{
    /// <summary>
    /// Build / demolish / building-panel state (ui-input-render §3.1-3.2, §4.2-4.3, §2.8):
    /// B toggles the build menu (opening clears placing + demolish); picking a card enters placement
    /// mode — a ghost follows the hovered cell (its TOP-LEFT) tinted by <see cref="Simulation.PlaceReason"/>;
    /// LMB places (Shift keeps placing), RMB / Esc cancel. Demolish mode (bottom-bar button): LMB on a
    /// building demolishes it (Altar/Dragon refuse) and always ends the mode. Converter clicks open
    /// the recipe picker. Esc chain: recipe picker → placing/demolish + build menu.
    /// HandController routes world clicks here first.
    /// </summary>
    public class BuildController : MonoBehaviour
    {
        [SerializeField] GameRunner runner;
        [SerializeField] HandController hand;
        [SerializeField] FxService fx;
        [SerializeField] BuildingViewSync buildings;
        [SerializeField] PlacementPreview preview;
        [SerializeField] BuildMenuView buildMenu;
        [SerializeField] RecipePickerView recipePicker;
        [SerializeField] LinkEditorView linkEditor;
        [Header("M5 progression panels")]
        [SerializeField] UpgradeTreeView upgradeTree;
        [SerializeField] PavilionPanelView pavilionPanel;
        [SerializeField] DragonDialogView dragonDialog;
        [Header("ADR 0003 Spirit Bridges")]
        [SerializeField] BridgePanelView bridgePanel;
        [Header("ADR 0007 Sky-Bridge Shrine")]
        [SerializeField] ShrinePanelView shrinePanel;
        [Header("ADR 0007 requester NPCs")]
        [SerializeField] RequestPanelView requestPanel;

        IdleGroundsControls controls;

        public string Placing { get; private set; }
        public bool Demolishing { get; private set; }
        public bool BuildMenuOpen => buildMenu != null && buildMenu.IsOpen;
        public bool RecipePickerOpen => recipePicker != null && recipePicker.IsOpen;
        public bool LinkEditorOpen => linkEditor != null && linkEditor.IsOpen;
        public LinkEditorView LinkEditor => linkEditor;
        public bool UpgradeTreeOpen => upgradeTree != null && upgradeTree.IsOpen;
        public bool PavilionOpen => pavilionPanel != null && pavilionPanel.IsOpen;
        public bool DragonDialogOpen => dragonDialog != null && dragonDialog.IsOpen;
        public bool BridgePanelOpen => bridgePanel != null && bridgePanel.IsOpen;
        public BridgePanelView BridgePanel => bridgePanel;
        public bool ShrinePanelOpen => shrinePanel != null && shrinePanel.IsOpen;
        public ShrinePanelView ShrinePanel => shrinePanel;
        public bool RequestPanelOpen => requestPanel != null && requestPanel.IsOpen;
        public RequestPanelView RequestPanel => requestPanel;
        public UpgradeTreeView UpgradeTree => upgradeTree;
        public PavilionPanelView PavilionPanel => pavilionPanel;
        public DragonDialogView DragonDialog => dragonDialog;
        public bool AnyPanelOpen => BuildMenuOpen || RecipePickerOpen || LinkEditorOpen || PavilionOpen || BridgePanelOpen || ShrinePanelOpen || RequestPanelOpen || UpgradeTreeOpen || DragonDialogOpen;
        /// <summary>Building under the cursor (null in void / when over UI).</summary>
        public Building Hovered { get; private set; }
        public string HoveredArea { get; private set; }
        public PlacementPreview Preview => preview;
        /// <summary>Last placement / demolish refusal (for automation + tests).</summary>
        public string LastRefusal { get; private set; }

        Simulation Sim => runner.Sim;

        void Awake()
        {
            if (runner == null) runner = GameRunner.Instance;
            if (hand == null) hand = FindFirstObjectByType<HandController>();
            controls = new IdleGroundsControls();
        }

        void OnEnable() { controls ??= new IdleGroundsControls(); controls.Gameplay.Enable(); }
        void OnDisable() => controls?.Gameplay.Disable();
        void OnDestroy() => controls?.Dispose();

        void Start()
        {
            if (buildings != null) buildings.Highlight = HighlightFor;
            if (preview != null) preview.Hide();
        }

        void Update()
        {
            if (runner == null || runner.Sim == null) return;
            if (controls.Gameplay.Build.WasPressedThisFrame()) ToggleBuildMenu();
            if (controls.Gameplay.Cancel.WasPressedThisFrame() && !TryEscape()) MobileLayer.OnBackWithNothingOpen();

            Hovered = null; HoveredArea = null;
            if (hand != null && hand.CursorOver && hand.CursorArea != null)
            {
                HoveredArea = hand.CursorArea;
                Hovered = Sim.World.BuildingAt(hand.CursorArea, hand.LRow, hand.LCol);
            }
            UpdatePreview();
            UpdateDemolishTag();
        }

        // ================= modes =================

        public void ToggleBuildMenu()
        {
            if (BuildMenuOpen) CloseBuildMenu();
            else OpenBuildMenu();
        }

        public void OpenBuildMenu()
        {
            Placing = null; Demolishing = false;
            CloseRecipePicker(); CloseLinkEditor(); ClosePavilion(); CloseBridgePanel(); CloseShrinePanel(); CloseRequestPanel();
            if (buildMenu != null) buildMenu.Open();
        }

        public void CloseBuildMenu() { if (buildMenu != null) buildMenu.Close(); }

        /// <summary>Card click: enter placement mode (the menu closes).</summary>
        public void BeginPlacing(string type)
        {
            if (runner.Config.Building(type) == null) return;
            CloseBuildMenu();
            CloseRecipePicker(); CloseLinkEditor();
            Demolishing = false;
            Placing = type;
        }

        public void ToggleDemolish()
        {
            bool on = !Demolishing;
            CancelModes();
            CloseBuildMenu();
            CloseLinkEditor();
            Demolishing = on;
        }

        public void CancelModes() { Placing = null; Demolishing = false; if (preview != null) preview.Hide(); }

        /// <summary>
        /// Esc chain (ui.js onKeyDown U:3178): (the C#-only confirm dialog) → tree → recipe picker → roster →
        /// link editor → dragon dialog → stats → help → welcome
        /// (MetaUiController) → placing/demolish + build menu.
        /// </summary>
        public void Escape() => TryEscape();

        /// <summary>The Esc chain; true = something was closed / cancelled (Android Back opens the pause menu when false).</summary>
        public bool TryEscape()
        {
            var meta = MetaUiController.Instance;
            if (meta != null && meta.EscapeConfirm()) return true;     // a yes/no confirm sits above everything
            if (GameMenuView.Instance != null && GameMenuView.Instance.Escape()) return true;   // the Help / Settings menu (vp_bar)
            if (UpgradeTreeOpen) { upgradeTree.Close(); return true; }
            if (RecipePickerOpen) { CloseRecipePicker(); return true; }
            if (PavilionOpen) { pavilionPanel.Close(); return true; }
            if (BridgePanelOpen) { bridgePanel.Close(); return true; }
            if (ShrinePanelOpen) { shrinePanel.Close(); return true; }
            if (RequestPanelOpen) { requestPanel.Close(); return true; }
            if (LinkEditorOpen) { linkEditor.Escape(); return true; }  // picking backs out to the menu, then closes
            if (DragonDialogOpen) { dragonDialog.Continue(); return true; }
            if (meta != null && meta.Escape()) return true;            // M7 modals
            bool any = Placing != null || Demolishing || BuildMenuOpen;
            CancelModes();
            CloseBuildMenu();
            return any;
        }

        /// <summary>Placement or demolish mode is waiting for a world click (touch: drag the ghost, then tap the confirm button).</summary>
        public bool AimActive => Placing != null || Demolishing;

        // ================= world clicks (called by HandController) =================

        /// <summary>LMB steps 1-2 (§3.2). True = consumed (placing / demolish mode).</summary>
        public bool HandleWorldLeftClick(string area, double lx, double ly, bool shift)
        {
            // link picking captures ALL world clicks until done / cancelled (ui.js:2972)
            // (only clicks inside an unlocked region: void / locked clicks fall through like ui.js:2963-2970)
            if (linkEditor != null && linkEditor.Picking && area != null && runner.IsUnlocked(area)) { linkEditor.HandleWorldClick(area, lx, ly); return true; }
            if (Placing != null)
            {
                int row = (int)System.Math.Floor(ly / runner.Space.Cell), col = (int)System.Math.Floor(lx / runner.Space.Cell);
                TryPlace(area, row, col, shift);
                return true;
            }
            if (Demolishing)
            {
                var b = area != null ? Sim.BuildingAt(area, lx, ly) : null;
                TryDemolish(area, b);
                Demolishing = false;          // demolish mode always ends
                return true;
            }
            return false;
        }

        /// <summary>RMB step 1: cancel placing / demolish and stop.</summary>
        public bool CancelModeFromRightClick()
        {
            if (linkEditor != null && linkEditor.Picking) { linkEditor.Escape(); return true; }
            if (Placing == null && !Demolishing) return false;
            CancelModes();
            return true;
        }

        public string ReasonAt(string area, string type, int row, int col)
        {
            if (area == null) return "Off the edge";
            if (!runner.IsUnlocked(area)) return "Island locked";
            return Sim.PlaceReason(area, type, row, col);
        }

        public Building TryPlace(string area, int row, int col, bool keepPlacing = false)
        {
            if (Placing == null) return null;
            string why = ReasonAt(area, Placing, row, col);
            if (why != null)
            {
                LastRefusal = why;
                AudioService.Play("error");
                return null;
            }
            var b = Sim.PlaceGhost(area, Placing, row, col);
            if (b == null) { LastRefusal = "Blocked"; return null; }
            LastRefusal = null;
            if (!keepPlacing) { Placing = null; if (preview != null) preview.Hide(); }
            return b;
        }

        public bool TryDemolish(string area, Building b)
        {
            if (b == null) { LastRefusal = "Nothing here"; return false; }
            bool ok = Sim.Demolish(area, b.id);
            LastRefusal = ok ? null : "Can't demolish";
            if (!ok) AudioService.Play("error");
            if (!ok && fx != null)
            {
                var (x, y) = Sim.World.BuildingCenterPx(b);
                fx.FloaterAt(area, x, y, "Can't demolish", FxService.Danger);
            }
            return ok;
        }

        // ================= recipe picker =================

        public void OpenRecipePicker(string area, Building b)
        {
            if (recipePicker == null || b == null) return;
            CloseBuildMenu(); CloseBridgePanel(); CloseShrinePanel(); CloseRequestPanel();
            recipePicker.Open(area, b);
        }

        public void CloseRecipePicker() { if (recipePicker != null && recipePicker.IsOpen) recipePicker.Close(); }

        // ================= lantern link editor =================

        public void OpenLinkEditor(string area, Building lantern)
        {
            if (linkEditor == null || lantern == null) return;
            CloseBuildMenu(); CloseRecipePicker(); CloseBridgePanel(); CloseShrinePanel(); CloseRequestPanel();
            linkEditor.Open(area, lantern);
        }

        public void CloseLinkEditor() { if (linkEditor != null && linkEditor.IsOpen) linkEditor.Close(); }

        /// <summary>Clicking elsewhere on the map closes the one open building panel (ui.js:3014).</summary>
        public void CloseBuildingPanels() { CloseRecipePicker(); CloseLinkEditor(); ClosePavilion(); CloseBridgePanel(); CloseShrinePanel(); CloseRequestPanel(); }

        /// <summary>Spirit Bridge panel (ADR 0003): pairing list / partner + Unpair.</summary>
        public void OpenBridgePanel(string area, Building b)
        {
            if (bridgePanel == null || b == null) return;
            CloseBuildMenu(); CloseRecipePicker(); CloseLinkEditor(); ClosePavilion(); CloseShrinePanel(); CloseRequestPanel();
            bridgePanel.Open(area, b);
        }

        public void CloseBridgePanel() { if (BridgePanelOpen) bridgePanel.Close(); }

        /// <summary>Sky-Bridge Shrine panel (ADR 0007): the Tribute order, the next Island paid/need, later ones greyed.</summary>
        public void OpenShrinePanel(string area, Building b)
        {
            if (shrinePanel == null || b == null) return;
            CloseBuildMenu(); CloseRecipePicker(); CloseLinkEditor(); ClosePavilion(); CloseBridgePanel(); CloseRequestPanel();
            shrinePanel.Open(area, b);
        }

        public void CloseShrinePanel() { if (ShrinePanelOpen) shrinePanel.Close(); }

        /// <summary>Request panel (ADR 0007 §4): a requester NPC portrait, line and three request cards.</summary>
        public void OpenRequestPanel(string area, Building b)
        {
            if (requestPanel == null || b == null) return;
            CloseBuildMenu(); CloseRecipePicker(); CloseLinkEditor(); ClosePavilion(); CloseBridgePanel(); CloseShrinePanel();
            requestPanel.Open(area, b);
        }

        public void CloseRequestPanel() { if (RequestPanelOpen) requestPanel.Close(); }

        // ================= M5: Altar tree + pavilion roster =================

        public void OpenUpgradeTree()
        {
            if (upgradeTree == null) return;
            CloseBuildMenu(); CloseBuildingPanels(); CancelModes();
            upgradeTree.Open();
        }

        public void OpenPavilion(string area, Building b)
        {
            if (pavilionPanel == null || b == null) return;
            CloseBuildMenu(); CloseRecipePicker(); CloseLinkEditor(); CloseBridgePanel(); CloseShrinePanel(); CloseRequestPanel();
            pavilionPanel.Open(area, b);
        }

        public void ClosePavilion() { if (PavilionOpen) pavilionPanel.Close(); }

        // ================= preview + highlight =================

        void UpdatePreview()
        {
            if (preview == null) return;
            if (Placing == null || hand == null || !hand.CursorOver || hand.CursorArea == null) { preview.Hide(); return; }
            var def = runner.Config.Building(Placing);
            string area = hand.CursorArea;
            int row = hand.LRow, col = hand.LCol;
            string reason = ReasonAt(area, Placing, row, col);
            int cell = runner.Space.Cell;
            float reach = def.gather.enabled ? def.gather.radius : def.stoker.enabled ? def.stoker.radius + FormationFaceView.StokeSlackCells : 0f;
            var rgb = def.stoker.enabled ? ViewKit.Rgba(251, 146, 60, 1f) : ViewKit.Rgba(74, 222, 128, 1f);
            bool nearBottom = row + def.sizeH >= runner.Space.Cells - 1;
            preview.Show(runner.Space.PxToWorld(area, col * cell, row * cell), def.sizeW, def.sizeH,
                buildings != null && buildings.Sprites != null ? buildings.Sprites.Building(Placing) : runner.Database.BuildingIcon(Placing),
                reason, def.fuel, reach, rgb, nearBottom, runner.Database.BuildingArt(Placing));
            UpdateFeedback(area, def, row, col, reason, nearBottom);
        }

        // ================= VP-20: placement / demolish feedback =================

        string fbArea, fbType, fbReason; int fbRow = int.MinValue, fbCol, fbHandSig = int.MinValue; bool[] fbBlocked = new bool[0];
        string fbText;

        /// <summary>Text shown on the ghost: a precise reason when blocked, else the click hint and the cost with what the hand holds.</summary>
        public string FeedbackText => fbText;

        int HandSignature()
        {
            int h = 17;
            var hs = runner.State.hand;
            for (int i = 0; i < hs.Count; i++) h = h * 31 + (hs[i].item != null ? hs[i].item.GetHashCode() : 0) * 7 + hs[i].qty;
            return h;
        }

        int HandCount(string item)
        {
            int n = 0;
            var hs = runner.State.hand;
            for (int i = 0; i < hs.Count; i++) if (hs[i].item == item) n += hs[i].qty;
            return n;
        }

        string ItemName(string item) => runner.Config.Item(item)?.name ?? item;

        void UpdateFeedback(string area, BuildingDef def, int row, int col, string reason, bool nearBottom)
        {
            int sig = reason == null ? HandSignature() : 0;
            if (area == fbArea && Placing == fbType && row == fbRow && col == fbCol && reason == fbReason && sig == fbHandSig)
            {
                preview.SetFeedback(fbText, reason == null, nearBottom, fbBlocked);
                return;
            }
            fbArea = area; fbType = Placing; fbRow = row; fbCol = col; fbReason = reason; fbHandSig = sig;
            int w = def.sizeW, h = def.sizeH;
            if (fbBlocked.Length < w * h) fbBlocked = new bool[w * h];
            System.Array.Clear(fbBlocked, 0, fbBlocked.Length);
            var areaState = runner.State.Area(area);
            int N = runner.Space.Cells;
            if (areaState != null)
                for (int r = 0; r < h; r++)
                    for (int c = 0; c < w; c++)
                    {
                        int rr = row + r, cc = col + c;
                        bool bad = rr < 0 || cc < 0 || rr >= N || cc >= N
                            || (Sim.Occupancy.IsOccupied(areaState, rr, cc) && !(def.waterOnly && Sim.World.SurfacedSpawnAt(area, areaState, rr, cc) != null))
                            || (!def.anyZone && !def.waterOnly && Sim.World.InNoBuild(area, rr, cc))
                            || (def.waterOnly && !Sim.World.CellInZone(IdleGrounds.Sim.PondShape.ZoneKey, rr, cc));
                        fbBlocked[r * w + c] = bad;
                    }
            fbText = reason != null ? DescribeRefusal(area, def, row, col, reason) : DescribeCost(def);
            preview.SetFeedback(fbText, reason == null, nearBottom, fbBlocked);
        }

        static readonly System.Text.StringBuilder sb = new System.Text.StringBuilder(128);
        static readonly string OkHex = ColorUtility.ToHtmlStringRGB(WorldLabel.GoodColour), BadHex = ColorUtility.ToHtmlStringRGB(WorldLabel.BadColour),
            GoldHex = ColorUtility.ToHtmlStringRGB(WorldLabel.GoldColour), MutedHex = ColorUtility.ToHtmlStringRGB(WorldLabel.MutedColour);

        /// <summary>Which quest / Island / stage reveals a locked type ("finish Quest 4: Bush whacker").</summary>
        string LockedHint(string type)
        {
            var cfg = runner.Config;
            foreach (var r in cfg.reveal)
            {
                if (r.building != type || r.any.Count == 0) continue;
                var c = r.any[0];
                if (c.kind == RevealKind.Quest)
                {
                    int qi = cfg.QuestIndex(c.key);
                    if (qi >= 0) return "finish Quest " + (qi + 1) + ": " + cfg.quests[qi].name;
                }
                break;
            }
            return Sim.Buildings.UnlockReason(type) ?? "not available yet";
        }

        string DescribeCost(BuildingDef def)
        {
            sb.Clear();
            sb.Append("Click: place  <color=#").Append(MutedHex).Append(">(Esc: cancel)</color>");
            if (def.cost != null && def.cost.Count > 0)
            {
                sb.Append("\n<color=#").Append(MutedHex).Append(">Cost (in hand/need):</color> ");
                for (int i = 0; i < def.cost.Count; i++)
                {
                    var c = def.cost[i];
                    int have = HandCount(c.item), qty = Sim.Buildings.CostQty(def, c);   // the gate utility (ADR 0007 §4)
                    if (i > 0) sb.Append("  ");
                    sb.Append(ItemName(c.item)).Append(' ')
                      .Append("<color=#").Append(have >= qty ? OkHex : BadHex).Append('>').Append(have).Append("</color>")
                      .Append("<color=#").Append(GoldHex).Append(">/").Append(qty).Append("</color>");
                }
            }
            return sb.ToString();
        }

        string DescribeRefusal(string area, BuildingDef def, int row, int col, string reason)
        {
            switch (reason)
            {
                case "Locked":
                    return "Locked: " + LockedHint(fbType);
                case "Island locked":
                    return "Locked: open this Island first";
                case "Off the edge":
                    return "Off the edge of the Island";
                case "Blocked":
                    for (int r = row; r < row + def.sizeH; r++)
                        for (int c = col; c < col + def.sizeW; c++)
                        {
                            var b = Sim.World.BuildingAt(area, r, c);
                            if (b != null) return "Blocked: overlaps " + (runner.Config.Building(b.type)?.name ?? b.type);
                        }
                    return "Blocked: something is in the way (red cells)";
                case "Fuel rack blocked":
                    return "Blocked: the fuel rack needs 3x2 free cells on the left";
                case "Water only":
                    return "Not here: build it on the water";
                default:
                    return reason.StartsWith("Build ") ? "Not here: " + char.ToLowerInvariant(reason[0]) + reason.Substring(1) : reason;
            }
        }

        // demolish: a tag over the hovered building with the refund preview, or a mode hint at the cursor
        PlatedText demolishTag;
        Building dmBuilding; bool dmBuilt; string dmText;
        /// <summary>Demolish-mode tag text (refund preview / mode hint), null when hidden.</summary>
        public string DemolishText => demolishTag != null && demolishTag.isActiveAndEnabled ? demolishTag.Shown : null;

        void UpdateDemolishTag()
        {
            bool on = Demolishing && hand != null && hand.CursorOver && hand.CursorArea != null;
            if (!on) { if (demolishTag != null) demolishTag.Show(false); dmBuilding = null; return; }
            if (demolishTag == null)
            {
                demolishTag = PlatedText.Create(null, "DemolishTag", WorldLabel.TextPx, PlatedText.Pivot.Above);
                demolishTag.Label.priority = 30; demolishTag.Label.hideAboveZoom = 99f; demolishTag.Label.clampToView = true;
            }
            demolishTag.Show(true);
            int cell = runner.Space.Cell;
            var b = Hovered;
            if (b == null)
            {
                if (dmBuilding != null || dmText == null || !dmText.StartsWith("Demolish:"))
                { dmBuilding = null; dmText = "Demolish: click a building  <color=#" + MutedHex + ">(Esc: stop)</color>"; }
                demolishTag.Label.SetAnchor(runner.Space.PxToWorld(hand.CursorArea, (hand.LCol + 0.5) * cell, hand.LRow * cell - 4));
                demolishTag.Set(dmText, WorldLabel.TextColour, PixelSprites.Blocked);
                return;
            }
            var def = runner.Config.Building(b.type);
            if (b != dmBuilding || b.built != dmBuilt)
            {
                dmBuilding = b; dmBuilt = b.built;
                dmText = DescribeRefund(b, def);
            }
            var view = buildings != null ? buildings.Find(HoveredArea, b.id) : null;
            float top = view != null ? view.ArtTop : 0f;
            var tl = runner.Space.PxToWorld(HoveredArea, b.col * cell, b.row * cell);
            demolishTag.Label.SetAnchor(tl + new Vector3((def != null ? def.sizeW : 1) * 0.5f, top + ViewKit.U(3f), 0f));
            demolishTag.Set(dmText, WorldLabel.TextColour, def == null || def.indestructible ? PixelSprites.Blocked : PixelSprites.Box);
        }

        string DescribeRefund(Building b, BuildingDef def)
        {
            string name = def != null ? def.name : b.type;
            if (def == null || def.indestructible) return "Can't demolish " + name;
            sb.Clear();
            sb.Append("Click: demolish ").Append(name).Append("  <color=#").Append(MutedHex).Append(">(Esc: stop)</color>\n");
            int parts = 0;
            if (b.built)
            {
                foreach (var c in def.cost)
                {
                    int qty = Sim.Buildings.CostQty(def, c);
                    if (qty <= 0) continue;
                    sb.Append(parts++ == 0 ? "Returns " : ", ").Append("<color=#").Append(OkHex).Append(">+").Append(qty).Append("</color> ").Append(ItemName(c.item));
                }
                if ((b.type == "storehouse" || def.seal.enabled) && b.item != null && b.qty > 0)
                    sb.Append(parts++ == 0 ? "Returns " : ", ").Append("<color=#").Append(OkHex).Append(">+").Append(b.qty).Append("</color> ").Append(ItemName(b.item)).Append(" stored");
            }
            else
                foreach (var e in b.paid)
                {
                    int q = e.qty;
                    if (q <= 0) continue;
                    sb.Append(parts++ == 0 ? "Returns " : ", ").Append("<color=#").Append(OkHex).Append(">+").Append(q).Append("</color> ").Append(ItemName(e.item));
                }
            if (parts == 0) sb.Append("<color=#").Append(MutedHex).Append(">Nothing to return</color>");
            return sb.ToString();
        }

        (bool, bool, bool, bool) HighlightFor(BuildingView v)
        {
            bool hovered = Hovered != null && v.Building == Hovered && v.Area == HoveredArea && Placing == null;
            bool selected = RecipePickerOpen && recipePicker.Area == v.Area && recipePicker.BuildingId == v.Building.id;
            bool hover = hovered && !Demolishing && v.Building.built;
            bool reach = false;
            if (LinkEditorOpen && linkEditor.Area == v.Area)
            {
                int id = v.Building.id;
                bool cand = linkEditor.IsCandidate(id);
                // edited lantern + chosen source gold; valid picks outlined, gold while hovered
                selected = id == linkEditor.LanternId || (linkEditor.Picking && id == linkEditor.SourceId) || (cand && hovered);
                hover = cand && !selected;
                reach = v.Def != null && v.Def.gather.enabled;      // every stone of the region shows its circle
            }
            return (hover, selected, hovered && Demolishing, reach);
        }

        public static bool ShiftHeld => Keyboard.current != null && Keyboard.current.shiftKey.isPressed;
    }
}
