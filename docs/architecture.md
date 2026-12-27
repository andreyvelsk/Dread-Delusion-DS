# Architecture

The companion is split into two independent parts that communicate over a local TCP connection
using JSON lines:

- **game plugin** — runs inside Dread Delusion (Unity IL2CPP, BepInEx 6);
- **page** — runs in the DroidDeck WebView on the bottom screen.

Between them sits the **DroidDeck bridge** (`CompanionBridge`), which listens on the TCP port and
relays messages in both directions.

## Components

### Game plugin (`src/`)

| Component | File | Responsibility |
|---|---|---|
| `CompanionPlugin` | [`src/CompanionPlugin.cs`](../src/CompanionPlugin.cs:1) | BepInEx entry point, Harmony patch installation, environment reading |
| `CompanionRuntime` | [`src/application/CompanionRuntime.cs`](../src/application/CompanionRuntime.cs:1) | Command queue, deduplication, snapshot publishing |
| `DreadDelusionV1Reader` | [`src/game-adapter/DreadDelusionV1Reader.cs`](../src/game-adapter/DreadDelusionV1Reader.cs:1) | Reading the game state and executing commands |
| `QuickSlotSpriteProvider` | [`src/game-adapter/QuickSlotSpriteProvider.cs`](../src/game-adapter/QuickSlotSpriteProvider.cs:1) | Extracting icons from Unity sprites + cache |
| `CardSpriteProvider` | [`src/game-adapter/CardSpriteProvider.cs`](../src/game-adapter/CardSpriteProvider.cs:1) | Extracting card sprites (inventory border `DarkPaperHighlight`, highlight `testButton_Selected`, placeholders `IconUsable`/`IconSpells`, cross `EmblemCross`) + cache |
| `MapSpriteProvider` | [`src/game-adapter/MapSpriteProvider.cs`](../src/game-adapter/MapSpriteProvider.cs:17) | Extracting map region sprites and layout + cache |
| `MapLayout` / `SpritePixelReader` / `PixelResampler` | [`src/game-adapter/`](../src/game-adapter/) | Region layout, sprite pixel reading, downscale |
| `PngEncoder` | [`src/game-adapter/PngEncoder.cs`](../src/game-adapter/PngEncoder.cs:1) | Encoding RGBA into a PNG data URL |
| `TcpLineClient` | [`src/transport/TcpLineClient.cs`](../src/transport/TcpLineClient.cs:1) | TCP client, line framing, reconnect |
| `StateSerializer` | [`src/protocol/StateSerializer.cs`](../src/protocol/StateSerializer.cs:1) | Serializing the snapshot to JSON |
| `UseCommand` / `CommandDeduplicator` | [`src/protocol/UseCommand.cs`](../src/protocol/UseCommand.cs:1) | Command parsing and replay protection |
| `AssetCache` / `AssetsHello` | [`src/protocol/AssetCache.cs`](../src/protocol/AssetCache.cs:1) | Static asset cache key and `assets_hello` handshake parsing |
| `ResourceSnapshot` / `QuickSlotSnapshot` / `SpellSlotSnapshot` | [`src/domain/`](../src/domain/) | State models (resources, item slots, spell slots) |
| `MapSnapshot` / `MapSnapshotComparer` | [`src/domain/`](../src/domain/) | Map model and separate asset/state comparison |
| `CardSnapshot` | [`src/domain/CardSnapshot.cs`](../src/domain/CardSnapshot.cs:1) | Card sprite model (items and spells: slot background, highlight, placeholders, cross) |
| `QuestSnapshot` / `QuestSnapshotComparer` | [`src/domain/`](../src/domain/) | Active quest journal model and structural comparison |
| `InventorySnapshot` / `InventorySnapshotComparer` | [`src/domain/`](../src/domain/) | Inventory Useables model (items, version) and structural comparison |
| `InventorySnapshotProvider` | [`src/game-adapter/InventorySnapshotProvider.cs`](../src/game-adapter/InventorySnapshotProvider.cs:1) | Useables filter + game-order `List.Sort`, fields and icons |
| `ResourceSnapshotComparer` | [`src/domain/ResourceSnapshotComparer.cs`](../src/domain/ResourceSnapshotComparer.cs:1) | Structural snapshot comparison |
| `PlayerSnapshot` / `PlayerSnapshotComparer` | [`src/domain/PlayerSnapshot.cs`](../src/domain/PlayerSnapshot.cs:1) | Player Character stats model (3 cards + 8 stats) and structural comparison |
| `PlayerSnapshotProvider` | [`src/game-adapter/PlayerSnapshotProvider.cs`](../src/game-adapter/PlayerSnapshotProvider.cs:1) | Character stats reader (CharStatSlot refresh, buff colours, equipped weapon icons) |

### Page (`packages/dreaddelusion/page/`)

| Component | File | Responsibility |
|---|---|---|
| `DDProtocol` | [`page/protocol.js`](../packages/dreaddelusion/page/protocol.js:1) | Parsing and validation of incoming messages |
| `DDStore` | [`page/state-store.js`](../packages/dreaddelusion/page/state-store.js:1) | Page state, `seq` ordering, statuses, map data; `hydrate`/`onAssets`/`assetsSnapshot` for the asset cache |
| `DDAssetCache` | [`page/asset-cache.js`](../packages/dreaddelusion/page/asset-cache.js:1) | IndexedDB cache of static assets (a single `current` record) |
| `DDView` | [`page/resource-view.js`](../packages/dreaddelusion/page/resource-view.js:1) | Legacy slot list (used only by the page tests) |
| `DDInventoryView` | [`page/inventory-view.js`](../packages/dreaddelusion/page/inventory-view.js:1) | Two card rows: spells (6 slots; locked / empty / spell / active) and items (6 slots; empty / item / active) |
| `DDInventoryItemsView` | [`page/inventory-items-view.js`](../packages/dreaddelusion/page/inventory-items-view.js:1) | Inventory → Useables tab: card grid, index selection, detail column with `[[…]]`/TMP markup |
| `DDMapView` | [`page/map-view.js`](../packages/dreaddelusion/page/map-view.js:1) | Canvas map rendering, zoom/pan |
| `DDQuestView` | [`page/quest-view.js`](../packages/dreaddelusion/page/quest-view.js:1) | Active quest list + quest description panel, TMP markup rendering |
| `DDJournalView` | [`page/journal-view.js`](../packages/dreaddelusion/page/journal-view.js:1) | Top-tab/sub-tab frame painting, icons and tab switching |
| `DDPlayerView` | [`page/player-view.js`](../packages/dreaddelusion/page/player-view.js:1) | Player stats list (icons + values) and detail panel, local selection |
| `DDBridge` | [`page/bridge-client.js`](../packages/dreaddelusion/page/bridge-client.js:1) | Connection to `window.droiddeck` |
| `app.js` | [`page/app.js`](../packages/dreaddelusion/page/app.js:1) | Wiring: store creation, tabs, sending `quick_select`/`quick_use`/`spell_select`/`inventory_use` |

## Data flow

### State publishing (game → page)

```
DelusionStats.SlowUpdate (Unity main thread)
  └─ Harmony postfix → CompanionPlugin.OnStats
       └─ DreadDelusionV1Reader.Read
            ├─ characterStats → health / magic / stamina (the page ignores them)
            ├─ DelusionEquipment.eqpUseables → 6 item slots (+ Item.isStackable)
            │    └─ QuickSlotSpriteProvider.TryGetDataUrl (cache)
            └─ DelusionEquipment.eqpSpells → 6 spell slots
                 ├─ CharacterStats.spellQuickSlot → activeIndex
                 ├─ CharacterStats.casting → availableCount
                 └─ QuickSlotSpriteProvider.TryGetDataUrl (cache)
       └─ CompanionRuntime.Publish
            ├─ ResourceSnapshotComparer.StructuralEquals  (no changes → exit)
            ├─ stabilization of item and spell slot versions
            └─ StateSerializer.Serialize → TcpLineClient.Publish (latest-wins)
```

`TcpLineClient` keeps only the **last** snapshot and sends it on a background thread. Intermediate
snapshots are not accumulated. A snapshot is sent **immediately on change** (no rate window), so
the page receives the freshest values. Reading runs on every game tick — it is cheap because icons
are cached and identical snapshots are not serialized.

### Spell data flow (game → page)

```
DreadDelusionV1Reader.ReadSpells (Unity main thread)
  ├─ DelusionEquipment.eqpSpells → 6 slots (QuickSlotItem)
  │    └─ QuickSlotSpriteProvider.TryGetDataUrl (cache, ReturnItemSprite)
  ├─ CharacterStats.spellQuickSlot → activeIndex
  └─ CharacterStats.casting → availableCount = 1 + clamp(floor(casting/10) − 1, 0, 5)
       └─ SpellSlotSnapshot.Create (invariant validation)
CompanionRuntime.Publish
  ├─ ResourceSnapshotComparer.SpellSlotsEqual  (no changes → version does not grow)
  ├─ separate spell version counter (_spellVersion)
  └─ StateSerializer.Serialize → dd_state.spellSlots → TcpLineClient.Publish
Page
  └─ DDProtocol.parseSpellSlots → DDStore.state.spellSlots → DDInventoryView (spell row)
```

Spells travel in the same `dd_state` snapshot as items, but with a **separate version counter**
(`spellSlots.version`): a spell change does not bump `quickSlots.version` and vice versa. More on
reading: [`game-adapter.md`](game-adapter.md); on the format: [`protocol.md`](protocol.md).

### Map publishing (game → page)

```
DelusionStats.SlowUpdate (Unity main thread)
  └─ Harmony postfix → CompanionPlugin.OnStats
       └─ DreadDelusionV1Reader.ReadMap
            ├─ DelusionBooks.mapUI → MapSpriteProvider.TryRead
            │    ├─ assets (sprites + layout) — extracted once, cached by contextId
            │    └─ activeSelf of regions → open
            └─ GetPlayerMapPos → south / west; mapUI.hasCompass
       └─ CompanionRuntime.PublishMap
            ├─ MapSnapshotComparer.AssetsEqual  (no changes → assets are not sent)
            │    └─ StateSerializer.SerializeMapAssets + SerializeMapAsset → TcpLineClient.Send
            └─ MapSnapshotComparer.StateEquals  (no changes → state is not sent)
                 └─ StateSerializer.SerializeMapState → TcpLineClient.Send
```

Map assets (`map_assets` + `map_asset`) are sent once when the map appears and again after a
reconnect; the state (`map_state`) is sent on change and also again after a reconnect. More
details: [`map.md`](map.md).

### Quest journal publishing (game → page)

```
DelusionStats.SlowUpdate (Unity main thread)
  └─ Harmony postfix → CompanionPlugin.OnStats
       └─ DreadDelusionV1Reader.ReadQuests
            ├─ DelusionTasks.playerTasks.taskDataList → split by Task.isComplete, preserving order
            ├─ Task.taskID / taskTitle / activeStage.stageDescription
            └─ QuestSnapshotProvider → DelusionItemDatabase.ReturnSprite(taskSpriteID) → PNG cache
       └─ CompanionRuntime.PublishQuests
            ├─ QuestSnapshotComparer.StructuralEquals (no change → nothing serialized)
            └─ StateSerializer.SerializeQuestState → quest_state → TcpLineClient.Send
Page
  └─ DDProtocol.parseQuestState → DDStore.state.quests → DDQuestView.render (list + detail)
```

The quest journal is re-sent after a reconnect. The static journal art (the sub-tab icons
`IconQuest`, `IconQuestComplete`, `IconMap` and the decor sprites `DarkPaperPanel`,
`Side-Journal-Panel`, `DarkPaperButton`, `DarkPaperHighlight`, `DarkPaperButton_Disabled`,
`DarkPaperPanel_Highlight`) travels in the cached journal asset group.

### Inventory Useables publishing (game → page)

```
DelusionStats.SlowUpdate (Unity main thread)
  └─ Harmony postfix → CompanionPlugin.OnStats
       └─ DreadDelusionV1Reader.ReadInventory
            └─ InventorySnapshotProvider
                 ├─ DelusionInventory.inventoryData.inventoryDataList → filter USEABLE
                 ├─ List<ItemInstance>.Sort(rarity desc) → same order as the game page
                 ├─ ReturnItemName / ReturnItemDescription / rarity / amount / stackable
                 └─ QuickSlotSpriteProvider.TryGetDataUrl(item) → PNG cache
       └─ CompanionRuntime.PublishInventory
            ├─ InventorySnapshotComparer.StructuralEquals (no change → nothing serialized)
            └─ StateSerializer.SerializeInventoryState → inventory_state → TcpLineClient.Send
Page
  └─ DDProtocol.parseInventoryState → DDStore.state.inventory → DDInventoryItemsView.render
```

The backpack top-tab icon travels in the journal asset group as `backpack` / `backpack-active`
(from `mainTabButtons[0]`); `inventory` (sword), `player` (skull, `mainTabButtons[2]`) and
`quest` (goblet, `mainTabButtons[3]`) keep their ids. The Inventory tab's panels use the same
journal `panel` sprite as the quest panels; the card frames use `highlight`.

### Player stats publishing (game → page)

```
DelusionStats.SlowUpdate (Unity main thread)
  └─ Harmony postfix → CompanionPlugin.OnStats
       └─ DreadDelusionV1Reader.ReadPlayer
            └─ PlayerSnapshotProvider
                 ├─ 11 CharStatSlot (characterPanel, charSlotType=Skill) → RefreshValues once/context
                 ├─ contextTitle/contextString + static icons (EmblemArmour/Icon*) → PNG cache
                 ├─ CharacterStats.armour/damage/... GetValue() vs GetValueNoBuffs() → colours
                 └─ DelusionEquipment.eqpWeapons[0/1] ReturnStatValue/ReturnItemSprite
       └─ CompanionRuntime.PublishPlayer
            ├─ PlayerSnapshotComparer.StructuralEquals (no change → nothing serialized)
            └─ StateSerializer.SerializePlayerState → player_state → TcpLineClient.Send
Page
  └─ DDProtocol.parsePlayerState → DDStore.state.player → DDPlayerView.render
```

The Player tab's list cells show only icon + coloured value; the right detail panel shows the
selected stat's localized name, icon and description from the same snapshot. Selection is local.

### Command execution (page → game)

```
Click on a slot (page)
  └─ DDBridge.send → window.droiddeck.send
       └─ CompanionBridge → TCP → TcpLineClient (background thread)
            └─ CompanionRuntime.Receive
                 ├─ UseCommand.TryParse
                 ├─ TTL check (expiresAtMs)
                 └─ CommandDeduplicator.TryAccept → queue
DelusionPlayerActions.Update (Unity main thread)
  └─ Harmony postfix → CompanionPlugin.OnUpdate
       └─ CompanionRuntime.Process (one command per frame)
            └─ DreadDelusionV1Reader.Use
                 ├─ region / activity / timeScale / TTL checks
                 ├─ slot, item and state version checks
                 ├─ SwitchItem if needed
                 └─ QuickUseItem
```

For an inventory item second-tap the same queue runs
`DreadDelusionV1Reader.UseInventory`: it checks the inventory snapshot version and item identity
at `index` in both the snapshot and the live sorted Useables list, then calls
`DelusionPlayerActions.UseItemFromInv(item)` directly (the action behind the game's confirmation
dialog) and returns its result as `command_result`.

Commands are processed **one per frame** on the Unity main thread — this eliminates races with the
game logic.

### Static asset cache (page ↔ game)

Static assets (map, journal, cards) are cached on the page in IndexedDB so that a reload renders
them instantly and the game does not re-extract sprites. The cache key belongs to the game
([`AssetCache`](../src/protocol/AssetCache.cs:12)) and is sent in every `*_assets` message.

Page load — instant render without the network:

```
app.js
  ├─ DDAssetCache.load()            (IndexedDB dd-companion-assets / assets / "current")
  │    └─ { cacheKey, groups } | null
  ├─ DDStore.hydrate(cached)        (fill map/journal/cards and republish)
  │    └─ DDMapView / DDJournalView / DDInventoryView  → first frame from the cache
  └─ DDBridge.connect(store, getHello)
       └─ on "connected" status → assets_hello { cacheKey, have }  (once per connection)
```

Handshake and transfer skipping (game):

```
CompanionRuntime.Receive(assets_hello)
  └─ EnsureAssetConnectionStateLocked  (reset on ConnectionEpoch change)
       └─ _pageCacheKey / _pageHave / _assetsHelloReceived
CompanionPlugin.OnStats (every tick)
  ├─ ShouldSendAssets("map"|"journal"|"cards")
  │    ├─ hello received: key matches and group in have → false (do not extract or send)
  │    └─ no hello: grace 1500 ms → false until it expires, then true
  ├─ DreadDelusionV1Reader.ReadMap/ReadJournal/ReadCards(includeAssets)
  │    └─ includeAssets=false → TryRead is not called (dynamics are still read)
  └─ CompanionRuntime.PublishMap/PublishJournal/PublishCards
       └─ re-check ShouldSendAssets (idempotent) → StateSerializer(*_assets, cacheKey)
```

Persistence (page):

```
DDStore.onAssets → app.js (debounce ~750 ms, forced flush on pagehide)
  └─ DDAssetCache.save(cacheKey, groups)
       └─ put into "current": key matches → merge groups; different key → old groups dropped
```

**Cache invariant:** the `assets` store always holds **exactly one** record with the key
`"current"` of the form `{ key, groups, savedAt }`. The record is only overwritten (`put`), never
added; on a key change the old groups are discarded, and stray records are removed on `load()`.
Therefore the store does not grow on reloads or on a companion update. More on the contract:
[`protocol.md`](protocol.md); on the budget: [`performance.md`](performance.md).

## Thread model

| Thread | What it does |
|---|---|
| Unity main thread | Harmony hooks: state reading, command execution |
| `TcpLineClient` background tasks | Connection; a separate task reads incoming lines, another sends snapshots and results on a signal |
| WebView main thread | Message parsing, DOM rendering |

Cross-thread exchange uses thread-safe structures: `ConcurrentQueue` for commands and `lock` for
the last snapshot. Unity objects are read **only** on the main thread.

## Lifecycle

1. **Load.** BepInEx calls `CompanionPlugin.Load`. The plugin reads `DROIDDECK_COMPANION_TOKEN`
   and `DROIDDECK_COMPANION_PORT`, creates the transport and runtime, and installs the Harmony
   patches.
2. **Connect.** `TcpLineClient` connects to `127.0.0.1:20001`, sends the token as the first line,
   then the last snapshot.
3. **Run.** `SlowUpdate` reads the state on every tick; on change the snapshot is published
   immediately. On every `Update` at most one command is processed.
4. **Disconnect.** On connection loss the transport reconnects with exponential backoff
   (250 ms → 5 s) and replays the last snapshot.
5. **Unload.** `CompanionPlugin.Unload` stops the transport and clears the icon cache.

## Error handling

- State read error → `ResourceSnapshot.Unavailable` is published, the icon cache is cleared, and
  the error is logged once.
- Command execution error → `command_result` with `ok: false` is returned.
- Malformed incoming message → ignored (does not crash the game).
- Network error → reconnect with backoff.

## Related documents

- Message format: [`protocol.md`](protocol.md)
- Working with the game: [`game-adapter.md`](game-adapter.md)
- Map: [`map.md`](map.md)
- Performance: [`performance.md`](performance.md)
