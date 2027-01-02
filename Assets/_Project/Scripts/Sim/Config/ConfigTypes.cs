// Config POCOs mirroring old-game/js/data.js (DATA). Unity-serializer
// friendly: [Serializable], public fields, lists instead of maps (source key
// order preserved), string keys between defs, no polymorphism. Optional
// sub-configs carry an `enabled` flag (the Unity serializer never leaves a
// class field null). See docs/port/data-catalog.md.
using System;
using System.Collections.Generic;

namespace IdleGrounds.Sim
{
    /// <summary>An (item, quantity) pair — replaces JS `{item: qty}` maps (order kept).</summary>
    [Serializable]
    public class ItemQty
    {
        public string item;
        public int qty;
        public ItemQty() { }
        public ItemQty(string item, int qty) { this.item = item; this.qty = qty; }
        public override string ToString() => item + ":" + qty;
    }

    /// <summary>Drop spec `d(item,min,max)` (data.js:86).</summary>
    [Serializable]
    public class DropSpec
    {
        public string item;
        public int min;
        public int max;
        public DropSpec() { }
        public DropSpec(string item, int min, int max) { this.item = item; this.min = min; this.max = max; }
    }

    /// <summary>`rareDrop {item, chance}`. Empty item = none.</summary>
    [Serializable]
    public class RareDrop
    {
        public string item;
        public double chance;
        public RareDrop() { }
        public RareDrop(string item, double chance) { this.item = item; this.chance = chance; }
        public static bool IsSet(RareDrop r) => r != null && !string.IsNullOrEmpty(r.item);
    }

    public enum NodeInteraction { None, Chop, Instant, Break, Surface, Quarry }

    [Serializable]
    public class ItemDef
    {
        public string key;
        public string name;
        public string emoji;
        /// <summary>FUEL burn-ms (data.js:56); 0 = not a fuel.</summary>
        public int fuelMs;
        /// <summary>SOURCES hint text.</summary>
        public string sourceHint;
    }

    /// <summary>Inclusive cell rect (row/col).</summary>
    [Serializable]
    public class ZoneRect
    {
        public int r0, c0, r1, c1;
        public ZoneRect() { }
        public ZoneRect(int r0, int c0, int r1, int c1) { this.r0 = r0; this.c0 = c0; this.r1 = r1; this.c1 = c1; }
        public bool Contains(int r, int c) => r >= r0 && r <= r1 && c >= c0 && c <= c1;
        public override string ToString() => $"{r0}..{r1},{c0}..{c1}";
    }

    [Serializable]
    public class ZoneDef
    {
        public string key;
        public List<ZoneRect> rects = new List<ZoneRect>();
    }

    [Serializable]
    public class GridDef
    {
        /// <summary>
        /// Cells per side of an Island's play square: the one constant for code that needs it at compile time
        /// (<c>Island.Cells</c>, the editor builders). GRID.cells in game-data.json must say the same (ConfigLoaderTests and
        /// GameDatabaseTests check it); the Sim itself reads the loaded <see cref="cells"/>.
        /// </summary>
        public const int ShippedCells = 61;
        public int cell = 32;
        public int cells = ShippedCells;
        /// <summary>Multiplier of every <c>scaleWithArea</c> spawner target (GRID.nodeScale, ADR 0008); 0 = the old formula round((cells / 24)²).</summary>
        public int nodeScale = 0;
        public int margin = 10;
        public int gap = 5;
        public int buildingW = 3;
        public int buildingH = 3;
        public int PlayPx => cells * cell;
    }

    [Serializable]
    public class TestScaling
    {
        /// <summary>Dev fast mode (ADR 0004: off by default; flip it from the Game layer's dev menu).</summary>
        public bool enabled = false;
        public double timeScale = 0.2;
        public double costScale = 0.5;
    }

    [Serializable]
    public class TierDef
    {
        public string name;
        public int hits;                // 0 = unset (`|| 1`)
        public List<DropSpec> perHit = new List<DropSpec>();
        public List<DropSpec> drops = new List<DropSpec>();
        public double timer;
    }

    [Serializable]
    public class SpawnerDef
    {
        public string kind;
        public string zone;
        public List<int> sizes = new List<int>();
        public int target;
        public bool scaleWithArea = true;   // JS: `scaleWithArea === false` disables
        public double spacing;              // 0 = none
        public NodeInteraction interaction;
        public bool useTiers;
        public int swingMs;                 // 0 = default 350
        public string sprite;
        public int hits;                    // 0 = default 1
        public double regrow;               // 0 = default 10
        public List<DropSpec> perHit = new List<DropSpec>();
        public List<DropSpec> drops = new List<DropSpec>();
        public RareDrop rareDrop = new RareDrop();
    }

    [Serializable]
    public class FixtureDef
    {
        public string kind;
        public string zone;
        public int size;
        public NodeInteraction interaction;
        public int swingMs;                 // 0 = default 1000 (placeFixture)
        public string sprite;
        public int clicksPerDrop;           // 0 = default 5
        public string drop;
        public int dropMin;                 // 0 = unset (drops 1)
        public int dropMax;
        public bool autoTap;
        public RareDrop rareDrop = new RareDrop();
    }

    [Serializable]
    public class FieldGeneratorDef
    {
        public string kind;
        public string zone;
        public string item;
        public int intervalMs;
        public int cap;
        /// <summary>Upgrade field name that speeds it (e.g. "quarry"); empty = none.</summary>
        public string upgrade;
        public RareDrop rareDrop = new RareDrop();
    }

    [Serializable]
    public class BaitSpawnDef
    {
        public bool enabled;
        public string name;
        public string sprite;
        public int hp;
        public double speed;
        public List<DropSpec> drops = new List<DropSpec>();
    }

    [Serializable]
    public class EnemyDef
    {
        public bool enabled;
        public string zone;
        public string name;
        public string sprite;
        public int cap;
        public int hp;
        public double speed;
        public int respawnMs;
        public int attackMs;
        public List<DropSpec> drops = new List<DropSpec>();
        public BaitSpawnDef baitSpawn = new BaitSpawnDef();
    }

    /// <summary>AREAS entry merged with its WORLD entry and TIER_SPRITES.</summary>
    [Serializable]
    public class RegionDef
    {
        public string key;
        public string name;
        public string icon;
        public string verb;
        public string actionIcon;
        public string baseItem;
        public List<string> noBuild = new List<string>();
        public string speedLabel;
        public string timerLabel;
        public double surfaceWindow;        // 0 = default 3 s
        /// <summary>Zone of this Island's open water (JSON "water"): water-only buildings place there (Fishing "pond", Lotus
        /// Marsh "marsh", ADR 0007 Phase 4); empty = no water.</summary>
        public string waterZone;
        public string tierSprite;
        // WORLD
        public int rx, ry;
        /// <summary>Default world offset (cells) of this Island's top-left cell (ADR 0003, WORLD.islands). The scene overrides it at boot via Simulation.SetIslandOffsets.</summary>
        public int islandCol, islandRow;
        // SHRINE (ADR 0007 §1): the Island's Tribute at the Sky-Bridge Shrine
        /// <summary>1-based place in SHRINE.order (0 = no Tribute: the Center, or not in the order).</summary>
        public int tributeOrder;
        /// <summary>The Tribute (5 items); empty = no Tribute.</summary>
        public List<ItemQty> tribute = new List<ItemQty>();
        /// <summary>Where its Sky Path starts: an earlier Island's key, or <see cref="ShrineDef.PathFromShrine"/>.</summary>
        public string pathFrom;
        // content
        public List<TierDef> tiers = new List<TierDef>();
        public List<SpawnerDef> spawners = new List<SpawnerDef>();
        public List<FixtureDef> fixtures = new List<FixtureDef>();
        public List<FieldGeneratorDef> generators = new List<FieldGeneratorDef>();
        public EnemyDef enemies = new EnemyDef();
    }

    [Serializable]
    public class RecipeDef
    {
        public string name;
        public List<ItemQty> inputs = new List<ItemQty>();
        public string output;
        public int outputQty;
        public int timeMs;
        public int stockCap;                // 0 = default 20
    }

    [Serializable] public class GatherConfig { public bool enabled; public int radius; public int cap; }
    [Serializable] public class StokerConfig { public bool enabled; public int radius; public int cap; }
    [Serializable] public class LanternConfig { public bool enabled; public int rateMs; public double speed; }
    /// <summary>Spirit Bridge (ADR 0003): untyped buffer cap; beat + wisp speed base like a lantern.</summary>
    /// <summary>Spirit Bridge: <c>cap</c> = buffer size (and the receiver's in-flight reservation limit), <c>rateMs</c> = send beat,
    /// <c>speed</c> = sky wisp px/s, <c>carry</c> = items one sky wisp carries (balance pass 1).</summary>
    [Serializable] public class BridgeConfig { public bool enabled; public int cap = 20; public int rateMs = 1000; public double speed = 170; public int carry = 1; }
    [Serializable] public class SealConfig { public bool enabled; public int cap; }
    /// <summary>Generator building: one <c>item</c> per <c>intervalMs</c> up to <c>cap</c> lying around it; <c>rareItem</c> replaces a drop with
    /// probability <c>rareChance</c> (Spirit Paddy: a spirit herb now and then, ADR 0007 §4).</summary>
    [Serializable] public class GenBuildingConfig { public bool enabled; public string item; public int intervalMs; public int cap; public string rareItem; public double rareChance; }
    /// <summary>Spirit Snare (ADR 0007 §4, Steward Lin): strikes the nearest enemy within <c>radius</c> cells of its centre every <c>rateMs</c>.</summary>
    [Serializable] public class SnareConfig { public bool enabled; public int radius = 4; public int rateMs = 1000; public int damage = 1; }

    [Serializable]
    public class RosterConfig
    {
        public bool enabled;
        public int cap;
        public string recruit;
        public string food;
        public int foodCap;
        public List<ItemQty> foodValues = new List<ItemQty>();
        public string produce;
        public int produceMs;
        /// <summary>A produced unit is <c>rareItem</c> instead with probability <c>rareChance</c> (Beast Pen: a beast core now and then).</summary>
        public string rareItem;
        public double rareChance;
        /// <summary>Utility bonus that raises the roster cap by 2 per level (Beast Pen: "fury", Beast-Tamer Yao C). Empty = the
        /// Pavilion rule (Altar disciple cap + "hall").</summary>
        public string capBonus;
    }

    [Serializable]
    public class BuildingDef
    {
        public string key;
        public string name;
        public string icon;
        public int sizeW = 3;
        public int sizeH = 3;
        public List<ItemQty> cost = new List<ItemQty>();
        public bool unlocked;
        public int stageUnlock = -1;        // -1 = none
        public bool indestructible;
        public bool fuel;                   // burner with a fuel rack
        public bool anyZone;
        public bool waterOnly;
        public int cap;                     // storehouse cap (0 = none)
        public bool shrine;
        /// <summary>The Heavenly Gate (ADR 0007): built, it offers "Ascend to Immortality" — the ending. One per world.</summary>
        public bool ending;
        /// <summary>Buildable only on this Island (JSON "area"); null or "" (Unity serializes null strings as "") = any.</summary>
        public string onlyArea;
        public List<RecipeDef> recipes = new List<RecipeDef>();
        public GatherConfig gather = new GatherConfig();
        public StokerConfig stoker = new StokerConfig();
        public LanternConfig lantern = new LanternConfig();
        public SealConfig seal = new SealConfig();
        public RosterConfig roster = new RosterConfig();
        public GenBuildingConfig gen = new GenBuildingConfig();
        public BridgeConfig bridge = new BridgeConfig();
        public SnareConfig snare = new SnareConfig();
        /// <summary>A requester NPC (ADR 0007 §4): fixed, indestructible, never in the build menu; see <see cref="RequesterDef"/>.</summary>
        public bool requester;

        public bool IsConverter => recipes != null && recipes.Count > 0;
    }

    [Serializable]
    public class DragonStageDef
    {
        public List<ItemQty> needs = new List<ItemQty>();
        public string text;
    }

    [Serializable]
    public class DragonBuffDef
    {
        public string item;     // pill item id
        public string name;
        public string desc;
    }

    [Serializable]
    public class VitalityDef
    {
        public string item = "vitality_pill";
        public string name;
        public int ms = 45000;
        public int bonusDamage = 2;
        public int lootMult = 2;
    }

    [Serializable]
    public class CostLevel
    {
        public List<ItemQty> items = new List<ItemQty>();
    }

    [Serializable]
    public class UpgradeNodeDef
    {
        public string id;
        public string icon;
        public string name;
        public int x, y;
        public string area;
        public string type;
        public string desc;
        public List<string> links = new List<string>();
        public List<CostLevel> costs = new List<CostLevel>();
    }

    /// <summary>Translations of the JS quest goal lambdas (data.js:599-677).</summary>
    public enum QuestGoalKind
    {
        Unknown,
        /// <summary>cur = handCount(goalItem), need = goalNeed.</summary>
        HandCount,
        /// <summary>cur = Σ min(handCount(i.item), i.qty) over goalItems, need = goalNeed.</summary>
        HandCountCapped,
        /// <summary>cur = dragon.stage ≥ goalStage ? 1 : 0, need 1.</summary>
        DragonStageAtLeast,
        /// <summary>cur = stats[goalStat], need = goalNeed.</summary>
        StatAtLeast,
        /// <summary>cur = any of goalRegions unlocked ? 1 : 0, need 1.</summary>
        AnyRegionUnlocked,
        /// <summary>need = max(1, dragonTribute(goalStage)[goalItem]); stage &gt; goalStage ⇒ done;
        /// cur = min(need, handCount(goalItem) + (stage == goalStage ? dragon.paid[goalItem] : 0)).</summary>
        DragonTributeItem,
        // ---- Island onboarding (port-only quests; appended so serialized ints of the kinds above stay stable) ----
        /// <summary>Spirit Bridge setup shown as 3 steps: need = 3; cur = 3 once ≥ max(1, goalNeed) intact pairs
        /// exist, else min(2, Islands holding a built Spirit Bridge). JS: <c>ENGINE.bridgeSetupSteps(pairs)</c>.</summary>
        BridgePaired,
        /// <summary>cur = stats.bridgeDelivered (items sky wisps handed to a receiving bridge), need = goalNeed.</summary>
        BridgeDelivered,
        /// <summary>cur = FlowLedger runProduced[goalItem] (made this run), need = goalNeed. JS: <c>ENGINE.runProduced(item)</c>.</summary>
        ItemProducedThisRun,
    }

    [Serializable]
    public class QuestTarget
    {
        public string area;
        /// <summary>fixture | dragon | enemyZone | altar | building | shrine | bridge ; empty = none.
        /// shrine: the Sky-Bridge Shrine, where the Tribute of a locked Island is paid (area = that Island, or empty =
        /// the first locked one of the quest's goalRegions in the Shrine order). bridge: a Spirit Bridge on any Island (id "pair" = an unpaired one, "send" = a sender).</summary>
        public string kind;
        public string id;
    }

    [Serializable]
    public class QuestDef
    {
        public string id;
        public string icon;
        public string name;
        public string desc;
        public QuestGoalKind goalKind;
        public string goalItem;
        public string goalStat;
        public int goalStage;
        public int goalNeed;
        public List<string> goalRegions = new List<string>();
        public List<ItemQty> goalItems = new List<ItemQty>();
        /// <summary>Original JS lambda source (reference only).</summary>
        public string goalSource;
        public List<string> rewardReveal = new List<string>();
        public List<ItemQty> rewardItems = new List<ItemQty>();
        public List<string> builds = new List<string>();
        public QuestTarget target = new QuestTarget();
    }

    public enum RevealKind { Quest, Region, Stage, Islands, Request }

    [Serializable]
    public class RevealCond
    {
        public RevealKind kind;
        public string key;      // quest id / region key / request id (Stage: optional Island that must also be unlocked; null/"" = none)
        public int stage;
        /// <summary>Islands: revealed once at least this many Islands are unlocked.</summary>
        public int count;
    }

    [Serializable]
    public class RevealRule
    {
        public string building;
        public List<RevealCond> any = new List<RevealCond>();
    }

    /// <summary>A request reward (ADR 0007 §4): buildings revealed (REVEAL {"request": id}) and/or utility bonus levels.</summary>
    [Serializable]
    public class RequestRewardDef
    {
        /// <summary>Building types this request reveals.</summary>
        public List<string> reveal = new List<string>();
        /// <summary>Utility bonus levels it grants (key → level; a level never lowers an owned one). Read via <c>Simulation.Bonus(key)</c>.</summary>
        public List<ItemQty> bonus = new List<ItemQty>();
    }

    /// <summary>One item a request waits on before it can be finished (the † requests): <c>until</c> = an Island key
    /// (open it first), "stage:N" (the Dragon's stage N) or "request:&lt;id&gt;" (that request first, ADR 0007 ‡).</summary>
    [Serializable]
    public class RequestWait
    {
        /// <summary><c>until</c> prefix of a "‡" wait: another request (the same NPC's building reward) must be finished first.</summary>
        public const string RequestPrefix = "request:";
        public string item; public string until;
    }

    /// <summary>One of a requester's 3 requests (ADR 0007 §4).</summary>
    [Serializable]
    public class RequestDef
    {
        public string id;
        public List<ItemQty> needs = new List<ItemQty>();
        public RequestRewardDef reward = new RequestRewardDef();
        /// <summary>Reward name and one-line description (the panel's reward preview).</summary>
        public string name, desc;
        public List<RequestWait> waits = new List<RequestWait>();
    }

    /// <summary>REQUESTERS (ADR 0007 §4): a pre-placed NPC building on its Island with 3 requests, all open at once.</summary>
    [Serializable]
    public class RequesterDef
    {
        public string id;
        public string name, role, line;
        public string area;
        /// <summary>Building type of the NPC ("npc_kang"); <see cref="BuildingDef.requester"/>.</summary>
        public string building;
        /// <summary>Island-local top-left cell of the footprint (nudged to the nearest free spot when blocked).</summary>
        public int col, row;
        public List<RequestDef> requests = new List<RequestDef>();
    }

    /// <summary>SHRINE (ADR 0007 §1): the Sky-Bridge Shrine building and where it stands. The order and the
    /// Tributes live on the regions (<see cref="RegionDef.tributeOrder"/>, <see cref="RegionDef.tribute"/>).</summary>
    [Serializable]
    public class ShrineDef
    {
        /// <summary><see cref="RegionDef.pathFrom"/> value: the Sky Path starts at the Shrine itself (Celestial Peak).</summary>
        public const string PathFromShrine = "shrine";
        public string building = "sky_shrine";
        public string area = "center";
        /// <summary>Island-local top-left cell of the 5×5 footprint.</summary>
        public int col = 28, row = 1;
    }

    /// <summary>Scalar DATA constants + the engine.js constants table (engine-systems §0).</summary>
    [Serializable]
    public class GameBalance
    {
        /// <summary>SHRINE: the Sky-Bridge Shrine (ADR 0007 §1).</summary>
        public ShrineDef shrine = new ShrineDef();
        /// <summary>REQUESTERS: the Island NPCs and their requests (ADR 0007 §4), in data order.</summary>
        public List<RequesterDef> requesters = new List<RequesterDef>();
        // DATA
        public int handCap = 20;
        public int fuelSlots = 6;
        public int fuelCap = 60000;
        /// <summary>AUTOMATION_CLICKS: index i = level i+1.</summary>
        public List<int> automationClicks = new List<int> { 2, 6, 20 };
        public int questChain = 2;
        public int versionNum = 52;
        public string versionDesc;
        public int worldCols = 3;
        public int worldRows = 3;
        // world pace (ADR 0004 / 0007)
        /// <summary>"haste" bonus (ex Eternal Haste; ADR 0007 Storm Sage Lei C): every timer ×this per level.</summary>
        public double hasteStep = 0.98;
        /// <summary>Timers ×this once the dragon is awake.</summary>
        public double awakenedSpeed = 0.9;
        // engine.js constants (§0)
        public int groundCap = 600;
        public int groundHardCap = 900;
        public int protectedShare = 480;
        public int manualGraceMs = 4000;
        public int fixtureGraceMs = 8000;
        public int genRareIdle = 2;
        public int outputPileMax = 12;
        public int outputPileCells = 3;
        public int pileRecheckMs = 500;
        public int craftWindowMs = 60000;
        public int maxTickGap = 10000;
        public int maxTickEvents = 400;
        public int autoSkipLoose = 120;
        // engine.js literals used by M1 systems
        public int dropJitterPx = 16;
        public int pickupCollectPx = 12;
        public int settleMinPx = 18;
        public int respawnRetryMs = 500;
        public int spawnAttempts = 40;
        public double defaultSurfaceWindowSec = 3;
        public int defaultStockCap = 20;
        public int storehouseDefaultCap = 200;

        public int AutomationClicks(int level)
        {
            if (level <= 0 || automationClicks == null || automationClicks.Count == 0) return 0;
            return automationClicks[Math.Min(level, automationClicks.Count) - 1];
        }
    }
}
