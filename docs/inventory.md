# Inventory tab — usable items in the companion

The first top tab (the backpack) mirrors the in-game **Journal → Inventory** on its
**Useables** sub-category: the usable items in the player's inventory are shown in the game's
order as a grid of cards on the left, while the right column shows the selected item's name,
icon and description. There are no sub-tabs in the companion.

## Navigation (mirrors the game)

In the game, **Select** opens the journal on the Map sub-tab; **LT** cycles the top tabs
(Inventory → Equipment → Character → Quests) and **RB** cycles the inventory sub-categories. In
the companion:

- the top tabs are **Inventory** (backpack, first and default), **Resources** (sword — quick
  slots and spells) and **Journal** (goblet — quests and map); each tab uses the game's neutral
  sprite and its own active (`* selected`) sprite;
- the Inventory tab has no sub-tab row; it uses the full content opening;
- tapping an item card selects it (red highlight inside the game card border) and fills the
  description column; tapping the already active card uses the item immediately — the companion
  skips the game's "Use item?" confirmation dialog, so the second tap is the confirmation.

## Data source (probe-verified)

The in-game inventory list is `DelusionInventory.instance.inventoryData.inventoryDataList`
(`List<ItemInstance>`), containing every item in the inventory. The Useables page filters it by
`item.item.itemCategory == ItemCategory.USEABLE` (36 of 87 items in the probe save) and sorts it
with the game's `List<ItemInstance>.Sort` comparator on rarity descending (Poor < Common < Fine
< Shroomweave < Clockwork < Void < Emberian). Because the sort only compares rarity and is
unstable, items of the same rarity keep the same permutation as the game only when the same
`List.Sort` is used on the same filtered order; the companion does exactly that.

For each item:

- `InstanceId` — `item.itemInstanceID` (NOT unique: stacks of the same item share it with
  `itemID`, so selection and commands are addressed by list **index**);
- `ItemId` — `item.item.itemID`;
- `Name` — `item.ReturnItemName()`;
- `Description` — `item.ReturnItemDescription()` (raw text with `\r\n` line breaks and `[[…]]`
  highlight markup, rendered as red highlights without the brackets);
- `Rarity` — `item.rarity.ToString()`;
- `Amount` — `item.amount`;
- `Stackable` — `item.item.isStackable`;
- `Icon` — `QuickSlotSpriteProvider.TryGetDataUrl(item)` (`item.ReturnItemSprite()`, atlas
  sprites ~40–62 px; the same 128 px limit and cache as quick slots).

The fixed UI art comes from the existing journal and card asset groups: the card border is the
journal `highlight` sprite (`DarkPaperHighlight`, transparent interior so the paper panel shows
through), and both columns use the common quest-panel paper (`DarkPaperPanel`, journal `panel`).
The backpack top-tab icon is `mainTabButtons[0]` (`Inventory neutral` / `Inventory selected`),
shipped as the new `backpack` / `backpack-active` journal asset; the existing `inventory`
(sword) and `quest` (goblet) ids are unchanged for compatibility.

## Interaction and commands

The first tap on a non-active card is local only: it moves the red highlight and updates the
detail column; no command is sent (the game has no "current inventory item" state analogous to
the quick-slot active index). The second tap on the active card sends:

```json
{"v":1,"type":"command","command":"inventory_use","requestId":"…","index":0,
 "itemId":"wine","instanceId":"wine","stateVersion":4,"expiresAtMs":1797753000000}
```

`index` is the item's position in the `inventory_state.items` array and `stateVersion` is that
snapshot's `version`. The plugin validates the world state, the inventory snapshot availability
and version, and the item identity at the requested index in both the snapshot and the live
game list (by index, since instance ids can repeat), then calls
`DelusionPlayerActions.UseItemFromInv(liveItem)` directly and reports its boolean as the
command result. The game's own confirmation flow is `ConfirmPanel_UseItem.OnAccept` →
`DelusionInventory.ConfirmJournalItem` → `DelusionPlayerActions.UseItemFromInv`, so the
companion performs exactly the confirmed action without the dialog. A rejected use leaves the
selection unchanged.

## Backend

- [`InventorySnapshot`](../src/domain/InventorySnapshot.cs) — `Available`, ordered `Items` of
  `InventoryItem`s (`InstanceId`, `ItemId`, `Name`, `Description`, `Rarity`, `Amount`,
  `Stackable`, `Icon`), `Version` and `Reason`.
- [`InventorySnapshotComparer`](../src/domain/InventorySnapshotComparer.cs) — structural
  comparison (without `Version`) so unchanged inventories are not re-sent.
- [`InventorySnapshotProvider`](../src/game-adapter/InventorySnapshotProvider.cs) — filters and
  sorts the inventory list and reads the fields; every game read is guarded by `try/catch`.
- [`DreadDelusionV1Reader`](../src/game-adapter/DreadDelusionV1Reader.cs) — `ReadInventory` and
  `UseInventory`.
- [`CompanionRuntime`](../src/application/CompanionRuntime.cs) — `PublishInventory` sends
  `inventory_state` on change and after reconnect, assigning a version that grows on change;
  DEBUG repeated `assets_hello` (page hot reload) also resets the inventory cache so the next
  tick resends it.
- [`StateSerializer`](../src/protocol/StateSerializer.cs) — `inventory_state` serialization.
- [`UseCommand`](../src/protocol/UseCommand.cs) — `inventory_use` parsing (index 0–1023).

## Page

- [`index.html`](../packages/dreaddelusion/page/index.html) — four top tab buttons
  (`inventory` with `backpack`, `resources` with `inventory`, `player` with `player`, `journal`
  with `quest`) and the `#inventory` section: wide `#inventory-grid-panel` with the scrollable `#inventory-grid` and
  `#inventory-empty`, and the narrow `#inventory-detail-panel` with title, icon and description.
- [`inventory-items-view.js`](../packages/dreaddelusion/page/inventory-items-view.js) —
  renders the 4-column card grid (the same `.item-card` border/active highlight/amount badge
  as the quick-slot cards), keeps selection by index, updates the detail column and reuses the
  red `[[…]]` highlight rendering together with TMP `<br>` / colour markup. Empty and
  unavailable states show the item count / reason.
- [`journal-view.js`](../packages/dreaddelusion/page/journal-view.js) — default tab is
  `inventory`; the sub-tab row is shown only on the Journal tab.
- [`style.css`](../packages/dreaddelusion/page/style.css) — four tab windows, the two-column
  inventory layout (left column wider than the right), 4-column card grid and detail column;
  panel colours come from the shared design tokens and the runtime `panel` sprite.
- [`protocol.js`](../packages/dreaddelusion/page/protocol.js) /
  [`state-store.js`](../packages/dreaddelusion/page/state-store.js) — strict `inventory_state`
  validation and replacement; it is dynamic state (not part of the IndexedDB asset cache).
- [`app.js`](../packages/dreaddelusion/page/app.js) — sends `inventory_use` on the second tap.

## Tests

- Backend: [`tests/InventoryTests.cs`](../tests/InventoryTests.cs) — filter/order (including
  duplicate instance ids), fields/icons, unavailable cases, comparer, serializer, command
  parsing, `UseInventory` validation (index/version/identity, calls `UseItemFromInv` only when
  valid) and `PublishInventory` (version, reconnect, DEBUG hot-reload resend);
  [`tests/JournalTests.cs`](../tests/JournalTests.cs) — four top-tab icons including
  `backpack`; [`tests/ReaderTests.cs`](../tests/ReaderTests.cs) — journal asset counts.
- Page: [`preview/test-page.cjs`](../packages/dreaddelusion/preview/test-page.cjs) —
  `inventory_state` parsing, store replacement (dynamic, no onAssets), three-tab switching and
  default Inventory tab, grid rendering/selection by index/duplicate ids, second-tap `onUse`,
  detail markup (`[[…]]`, `<br>`, colours), empty/unavailable states and panel sprites/CSS.
