using System.Collections.Generic;
using IdleGrounds.Sim;

namespace IdleGrounds.Game
{
    /// <summary>
    /// The help modal sections, verbatim from ui.js <c>openHelp</c> (U:2312). Sections appear only once their
    /// content exists in the run (dragon stage / unlocked regions / ascended). Emoji are stripped for display
    /// by the view (the TMP font cannot draw them); &lt;b&gt; tags are TMP rich text.
    /// </summary>
    public static class HelpText
    {
        public const string Title = "❓ How to play";

        public static List<(string title, string body)> Sections(Simulation sim)
        {
            var G = sim.State;
            var cfg = sim.Config;
            int dr = G.dragon.stage;
            bool U(string k) => G.world.IsUnlocked(k);
            var fs = cfg.Building("furnace_spirit");
            var gs = cfg.Building("gathering_stone");
            int stokerCap = fs != null ? fs.stoker.cap : 0;
            string stokeReach = fs != null ? (fs.stoker.radius + FormationFaceView.StokeSlackCells).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : "?";
            int gatherCap = gs != null ? gs.gather.cap : 0;

            var S = new List<(string, string)>();
            S.Add(("🕹️ Controls", MobileUi.IsMobile
                ? "Drag one finger to look around, pinch to zoom. Tap a node, enemy or building; HOLD to keep harvesting, vacuuming or attacking. GIVE = hold on a building with items in hand (or switch the Give button on: every touch gives, tap drops one, hold keeps feeding). Swap rotates the stacks in your hand. Build opens the build menu: drag the ghost over the island, then confirm with Place. Back closes a panel, or opens the Menu."
                : "[WASD] pans the camera ([Shift] toggles 2× sprint), mouse wheel zooms, [B] opens the build menu, [Q] / [E] rotate the stacks in your hand, [Esc] cancels/closes or opens the Menu."));
            S.Add(("✋ Gathering & the hand",
                "Left-click resource nodes to harvest; HOLD to auto-swing. Items fall on the ground — hold left-click near them to vacuum into your hand (cap shown in the bottom bar); if you START the hold on an item, only that item type is vacuumed. RIGHT-click drops items / feeds buildings; the front stack feeds first ([Q] / [E] change which stack is in front). Holding right-click keeps feeding but stops at the target: it never spills onto the ground once the building is full."));
            S.Add(("🏗️ Buildings",
                "[B] places a ghost; right-click-feed it its cost to build. Left-click a converter to pick its recipe (switching drops its held stock). 🗑 Demolish refunds. Converters hold up to 20 of each input, and show what they are doing under the result icon: <b>Needs</b> an input (red), <b>No fuel</b> (red), <b>Stock full</b> (amber — inputs at the cap), <b>Output pile full</b> (amber — too much of its output is lying around it, so it waits until the pile is cleared or wisped away), or Working with crafts per minute. Island Tributes can be paid in installments: right-click the Sky-Bridge Shrine with what your hand holds, as often as you like — what you have paid is kept."));
            S.Add(("🔥 Fuel racks",
                "Every burner (Kiln, Forge, Pill Furnace, Star Anvil) has one FUEL RACK on its LEFT: right-click wood, bamboo, charcoal or firestone into it (charcoal burns 4× longer than wood, firestone 12×). Fuel is separate from ingredients — recipes never consume it, only the burn does. A Furnace Spirit 🕯️ (holds " + stokerCap + ") tops up every burner whose CENTRE is inside its dashed circle (" + stokeReach + " cells) from its own stash; hover it to see the range."));
            S.Add(("🏛️ Altar upgrades",
                "Click the Altar to open the upgrade tree. Select a node, then right-click-feed the Altar the cost shown on it. Switching refunds what you fed."));
            S.Add(("🐉 The Sleeping Dragon",
                "Feed it each stage's tribute (right-click) and it teaches new recipes. Its current wish is written on it."));
            S.Add(("🦊 Fox Spirits",
                "They prowl the red corner. Click to strike (hold to auto-attack); they drop Spirit Essence. The tree's combat branch adds damage, more foxes and an AoE. RIGHT-click Beast Bait 🪱 (Cauldron) inside their zone to lure a Spirit Boar 🐗 — tough, but the only Beast Bone source. Right-click a Vitality Pill 💊 (Cauldron) in hand to quaff it for Martial Vigor: +2 attack and doubled beast loot for a while."));
            S.Add(("🫕 Dragon pills",
                "The Pill Furnace refines Qi Elixirs into four pills. Right-click one onto the dragon and it exhales a timed blessing (60s base, longer with Dragon Affinity): Ember = burners 2×, Verdant = regrow 2×, Swiftwind = wisps 2×, Stoneheart = double mining drops. A new pill replaces the active one."));
            S.Add(("🏮 Wisp network",
                "Gathering Stones 🧿 vacuum ground items inside their circle (hover one, or open a lantern's link menu, to see it; it holds " + gatherCap + " and shows n/cap). Wisp Lanterns ferry items: click a lantern to edit its links (Add link → source → target, served in order, one per beat; a dot per link shows sent / source empty / target refused / idle; amber also means the source holds nothing this target uses). Warding Seals 🈯 only pass their tuned item — right-click one with an item to retune. Storehouses 📦 buffer a single type; left-click any buffer to withdraw. Wisps cannot cross the sky on their own: links stay within one Island — to move items between Islands, build a Spirit Bridge on each, pair them (click a bridge), and link lanterns into the sending bridge and out of the receiving one. A link is refused if its target can never use the source's item (a Kiln can't take Planks)."));
            S.Add(("🧘 Disciples",
                "Build a Meditation Pavilion, then click it and Recruit disciples (each costs a Robe 🥋 from the Loom). Feed the pavilion Spirit Buns 🥟 (Mill) or Spirit Wine 🍶 (Brewery, worth 3×) by hand or wisp — while fed, each disciple cultivates Spirit Essence ✨. Disciple Mastery in the upgrade tree raises the cap."));
            if (dr >= 1) S.Add(("🔥 Forge & smelting",
                "The dragon taught you the Forge: feed it iron ore (wisps or hand) and it smelts Iron Bars automatically. Wood, charcoal and firestone are its FUEL — they go on the rack, not into the recipe."));
            if (U("volcano")) S.Add(("🌋 Volcano",
                "A molten Island yielding Obsidian and Firestone. Unlock its border by paying Iron Bars — the deep heat rewards those who have already mastered smelting."));
            if (U("grove")) S.Add(("🎋 Spirit Grove",
                "A serene Island growing Spirit Herb and Bamboo — cultivation reagents and a fast-burning fuel/building material."));
            // ADR 0007 Phase 4 Islands
            if (U("lotus")) S.Add(("🪷 Lotus Marsh",
                "A marsh Island: Spirit Lotus floats on the open water (surfaces like fish) and Reeds grow on the shore. Lotus Ponds stand ONLY on the marsh water. The Reed Press turns reeds into Paper and Rope; Lotus Maiden He's request opens the Lotus Distillery (Qi Elixirs from lotus, and Foundation Pills)."));
            if (U("thunder")) S.Add(("⚡ Thunder Crag",
                "A storm-struck Island: chop Thunderwood (a long-burning fuel) and break Storm Spires for Storm Crystals. A Lightning Rod collects storm crystals by itself; the Thunder Forge smelts Storm Iron and forges Thunder Steel."));
            if (U("ravine")) S.Add(("🐺 Azure Beast Ravine",
                "Azure Wolves roam the ravine in pairs: strike them for Beast Bone and Beast Cores. Bone heaps and soul vines grow here too. The Soul Refinery makes Soul Lamps; Beast-Tamer Yao's request opens the Beast Pen, where tamed beasts (Beast Bait, fed fish or buns) bring you bone and now and then a core."));
            if (U("tribulation")) S.Add(("🌩️ Tribulation Peak",
                "The scarred summit: break scar jade (Jade Shards, rarely Spirit Jade) and tap the Immortal Peach Tree at its heart. The Tribulation Array condenses Storm Crystals into Tribulation Essence — Celestial Peak's Tribute and the Heavenly Gate both need it. Tribulation Elder Mo's request opens the Immortal Furnace."));
            if (dr >= 2) S.Add(("🪸 Algae Farm",
                "Places ONLY in the fishing waters; passively grows algae around itself."));
            if (dr >= 3) S.Add(("🪴 Herb Garden",
                "Grows Spirit Herbs around itself on land — the cultivation herb."));
            if (dr >= 4) S.Add(("🐲 The Awakened Dragon",
                "It watches over the grounds and sheds Dragon Scales 🔶 beside itself (faster with a Dragon Shrine, which also lengthens blessings)."));
            S.Add(("🛠️ Troubleshooting logistics",
                "<b>Stone full</b> (red n/cap): its buffer is clogged, often by byproducts. Link the stone to targets and it only collects what those targets use, so strays stay on the ground. " +
                "<b>Low fuel</b>: a burner reading No fuel needs items on its left rack — or a Furnace Spirit in range with a stocked stash. " +
                "<b>Nothing moves</b>: check the link dot (amber = source empty, or it holds nothing this target uses; red = target refused/full) and that both ends sit on the SAME Island — only Spirit Bridges carry items across the sky. " +
                "<b>Automation skipping</b>: when too much of one item is lying around an Island, automation stops harvesting that item (a small amber 'Skipping' chip with its icon shows at the Island's top-left corner) until you vacuum it up or clear it away; other work carries on."));
            if (dr >= 4) S.Add(("⛩️ The Heavenly Gate",
                "The game's ending. Open Celestial Peak, then craft Talismans (Atelier) and Star Steel (Anvil), gather Dragon Scales, and raise the Heavenly Gate there (it can only stand on Celestial Peak) — the built gate glows gold; click it and choose Ascend to Immortality to play the ending. Afterwards your grounds stay exactly as they are and free play continues."));
            if (U("farm") || U("mine") || U("fishing")) S.Add(("🗺️ Islands",
                "Each Island has unique resources (Farm: rice & cotton & sand; Mine: iron ore; Fishing: fish, algae & spring water). Jade shards drop from the Center quarry rock and Mine jade veins. Islands open one by one at the Sky-Bridge Shrine on the Center's north edge: right-click it with the next Island's Tribute (installments count; left-click shows the order). A jade Sky Path then rises to the new Island."));
            else S.Add(("🗺️ Islands",
                "Locked Islands float beyond the sky. They open one by one at the Sky-Bridge Shrine on the Center's north edge: right-click it with the next Island's Tribute (left-click shows the order)."));
            S.Add(("🧑 Island folk & requests",
                "Each Island has one resident with three requests (a speech marker shows over them while one can be done). Left-click them to see the requests; Pick one, then right-click them with the items — your picked request is fed first. What you hand over is kept per request, so you can switch and come back. Rewards are new buildings or lasting boosts (more carry, Island automation, faster Spirit Bridges…). Requests are optional: the ending never needs them. A request that waits needs an item from an Island you have not opened yet."));
            S.Add(("📊 Stats",
                "The 📊 Stats button in the bottom bar tracks your running totals — playtime, everything gathered and crafted, foxes slain, buildings, whether you have reached the ending, and more."));
            return S;
        }
    }
}
