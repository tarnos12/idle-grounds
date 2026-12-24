# Idle Grounds

A cultivation-themed sandbox idle game: the player gathers physical items by hand across a continuous world, builds and feeds buildings, and automates hauling with spirit wisps on the way to awakening the Sleeping Dragon and raising the Heavenly Gate — one continuous game with no reset; free play continues after the ending (ADR 0007).

## Language

### World

**Island**:
One of the eleven 93×93-cell floating landmasses of the world (Center, Farm, Mine, Fishing, Volcano, Spirit Grove, Lotus Marsh, Thunder Crag, Azure Beast Ravine, Tribulation Peak, Celestial Peak), separated by open sky.
_Avoid_: Region, area, map, level

**Zone**:
A named rectangle of cells inside an Island (e.g. centre, a corner, a generator field) that scopes where things spawn or may be built.
_Avoid_: Field (except in a zone's own name), area

**Water zone**:
The Zone of an Island where water-only buildings (Algae Farm, Lotus Pond) may stand: the Fishing pond or the Lotus Marsh marsh (ADR 0007 Phase 4).

**Center**:
The starting Island — never the Altar building.

### Buildings

**Altar**:
The upgrade-shrine building in the Center where the player selects and pays for upgrades.
_Avoid_: Center (as a building name)

**Converter**:
A building that turns its input stock into output items according to its selected recipe.
_Avoid_: Producer, machine, crafter

**Burner**:
A Converter that must also burn fuel from its fuel rack to run (Forge, Kiln, Pill Furnace, Star Anvil).

**Generator building**:
A building that produces an item from nothing on a timer (Algae Farm, Herb Garden).
_Avoid_: Producer

**Sky-Bridge Shrine**:
The fixed, indestructible 5×5 building on the Center's north edge where Islands are unlocked: it takes the Tribute of the next Island in a fixed order (Mine, Fishing, Farm, Spirit Grove, Volcano, Lotus Marsh, Thunder Crag, Azure Beast Ravine, Tribulation Peak, Celestial Peak), right-click-fed in installments (ADR 0007 §1).
_Avoid_: unlock stele (retired), altar, gate

**Heavenly Gate**:
The ending building: buildable only on Celestial Peak once that Island is open and the Sleeping Dragon is awake; when built, "Ascend to Immortality" plays the ending and the world continues as free play (nothing resets).
_Avoid_: Ascension Gate (retired), portal

### Logistics

**Spirit Bridge**:
A building paired one-to-one with a Spirit Bridge on a different Island; each pair is one-way, with wisps carrying items across the sky from the sending bridge to the receiving bridge.
_Avoid_: Spirit Vault, portal

**Sky Path**:
The glowing jade bridge that rises from an earlier Island (Celestial Peak: from the Shrine) to an Island whose Tribute is paid. Visual only; Spirit Bridges still carry items.
_Avoid_: Spirit Bridge (that one carries goods)

### Paying into sinks

**Tribute**:
Items fed to the Sleeping Dragon to advance its stage, or (an Island's Tribute: 5 different items) fed to the Sky-Bridge Shrine to unlock that Island.

**Cost**:
The items required to construct a ghost building or buy an Altar upgrade level; may be paid in installments. (Islands take a Tribute, not a Cost.)
_Avoid_: Price, needs

**Needs**:
The still-unpaid remainder of a Tribute or Cost — not a concept of its own.

### Progression

**Ending**:
Choosing "Ascend to Immortality" at the built Heavenly Gate; it plays once (it can be replayed from the gate) and the game continues as free play.
_Avoid_: Win (the awakened Dragon is a mid-game moment, not the ending)

**Utility bonus**:
A permanent, named effect (e.g. extra carry, an Island's automation, cheaper Heavenly Gate) granted by a fulfilled request (ADR 0007 §4); saves from the ascension era carry them too, converted from the perks they owned.
_Avoid_: Perk

**Requester**:
The one fixed, indestructible NPC on each Island (Steward Lin on the Center, Foreman Kang on the Mine, ...) with three requests, all open at once; left-click opens the Request panel, right-click feeds the hand to the picked request (ADR 0007 §4).
_Avoid_: quest giver, vendor

**Request**:
An optional item order of a requester (paid in installments, kept per request) whose reward is a new building or a utility bonus. A request "waits" while one of its items comes from an Island not yet open, or (ADR 0007 Phase 4) from a building its own requester's other request reveals.
_Avoid_: quest (quests are the tutorial chain), task

### Retired (ADR 0007)

**Ascension**, **Ascension Points (AP)**, **Perk**, **Vow**, **Offering**, **Ascension Gate**: the old reset-and-replay loop. Removed from the game; old saves are migrated (perks become utility bonuses, a built Ascension Gate is refunded as ground items). Do not use these words for current mechanics.
