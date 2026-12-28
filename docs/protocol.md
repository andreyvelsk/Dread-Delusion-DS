# Protocol

The exchange between the game plugin and the page goes over a local TCP connection. Each message
is **one JSON line** in UTF-8, with `\n` (LF) as the line separator.

## Transport

| Parameter | Value |
|---|---|
| Address | `127.0.0.1:20001` (from [`companion.json`](../packages/dreaddelusion/companion.json:10)) |
| Role | DroidDeck listens (`listen`), the plugin connects as a client |
| Framing | line-based (`lines`), LF |
| Encoding | UTF-8 |
| Authentication | the first line of the connection is the token |
| Port | `DROIDDECK_COMPANION_PORT` (default `20001`) |
| Token | `DROIDDECK_COMPANION_TOKEN` |

### Token

The first line sent by the plugin after connecting is the secret from the
`DROIDDECK_COMPANION_TOKEN` environment variable. DroidDeck verifies it within 3 seconds and closes
the connection on a mismatch. The token must not contain line breaks.

### Size limits

- The plugin drops incoming lines longer than 8192 bytes.
- DroidDeck drops lines longer than 1 MiB.
- An icon in a snapshot is limited to 900 000 Base64 characters (checked on the page).
- The map background (`map_background`) is sent at full resolution and split into chunks of
  ≤ 800 000 characters so that each line fits the DroidDeck limit.

### Reconnect

On a disconnect the plugin reconnects with exponential backoff from 250 ms to 5 s. After
connecting, the **last** snapshot is re-sent so the page restores its state.

## Common fields

All messages contain:

| Field | Type | Description |
|---|---|---|
| `v` | number | Protocol version. Current — `1`. A mismatch → the message is rejected |
| `type` | string | Message type |

## Messages

### `dd_state` — state snapshot (game → page)

Sent on a state change. Built in
[`StateSerializer`](../src/protocol/StateSerializer.cs:9).

```json
{
  "v": 1,
  "type": "dd_state",
  "seq": 42,
  "play": true,
  "resources": {
    "health": { "current": 76, "max": 110 },
    "magic": { "current": 100, "max": 100 },
    "stamina": { "current": 24, "max": 120 }
  },
  "quickSlots": {
    "available": true,
    "activeIndex": 2,
    "version": 7,
    "reason": null,
    "slots": [
      { "instanceId": "…", "itemId": "throwableKnife", "name": "Throwable Knife",
        "rarity": "Poor", "amount": 67, "stackable": true, "icon": "data:image/png;base64,…" },
      null, null, null, null, null
    ]
  },
  "spellSlots": {
    "available": true,
    "activeIndex": 1,
    "availableCount": 4,
    "version": 3,
    "reason": null,
    "slots": [
      null,
      { "instanceId": "spellHome", "itemId": "spellHome", "name": "Return Home",
        "rarity": "Poor", "amount": 1, "stackable": false, "icon": "data:image/png;base64,…" },
      null,
      { "instanceId": "spellCharm", "itemId": "spellCharm", "name": "Charm",
        "rarity": "Poor", "amount": 1, "stackable": false, "icon": "data:image/png;base64,…" },
      null, null
    ]
  }
}
```

| Field | Type | Description |
|---|---|---|
| `seq` | integer ≥ 0 | Monotonic snapshot number. The page ignores a `seq` not greater than the last one |
| `play` | bool | `false` — the game is not in an active region; the page shows "loading" |
| `resources` | object | `health`/`magic`/`stamina`; each value is `{current, max}` or `null`. The plugin keeps sending them, but the page **ignores** them (the Resources tab shows only cards) |
| `quickSlots.available` | bool | Whether the quick slots are available |
| `quickSlots.activeIndex` | integer 0–5 or `null` | Index of the active slot |
| `quickSlots.version` | integer | Version of the slot contents; increases only on change |
| `quickSlots.reason` | string or `null` | Reason for unavailability |
| `quickSlots.slots` | array of 6 or `null` | Slots; `null` — an empty slot |
| `slots[].instanceId` | string | Item instance identifier |
| `slots[].itemId` | string | Game item identifier |
| `slots[].name` | string | Display name |
| `slots[].rarity` | string | Rarity |
| `slots[].amount` | integer | Amount |
| `slots[].stackable` | bool | `Item.isStackable`: the item stacks (potions, throwing knives). Optional: an older plugin does not send it, and the page treats its absence as `false` |
| `slots[].icon` | string or `null` | PNG data URL |
| `spellSlots.available` | bool | Whether the spell cards are available |
| `spellSlots.activeIndex` | integer 0–5 | Index of the active spell slot (`CharacterStats.spellQuickSlot`) |
| `spellSlots.availableCount` | integer 1–6 | How many of the 6 slots are unlocked by the "Casting" skill (`CharacterStats.casting`); the page draws the rest as locked |
| `spellSlots.version` | integer | Version of the spell slot contents; increases only on change |
| `spellSlots.reason` | string or `null` | Reason for unavailability |
| `spellSlots.slots` | array of 6 or `null` | Spell slots; `null` — an empty slot. The element fields are the same as for `quickSlots.slots[]` (`instanceId`, `itemId`, `name`, `rarity`, `amount`, `stackable`, `icon`) |

When `play` = `false`, the `resources`, `quickSlots` and `spellSlots` fields may be absent.

A snapshot is sent only on change — immediately, without a rate window. If changes arrive faster
than the transport can write them, only the **last** snapshot is kept and sent (latest-wins), so
`seq` numbers may have gaps — this is normal: the page still accepts only a `seq` greater than the
last one.

### `map_assets` — map layout (game → page, once)

Built in [`StateSerializer.SerializeMapAssets`](../src/protocol/StateSerializer.cs:31).
Sent once when the map appears (and again after a reconnect). Contains only the layout — sprites
are sent in separate `map_asset` messages, because the total payload (~4 MB Base64) exceeds the
DroidDeck line limit (1 MiB).

```json
{
  "v": 1,
  "type": "map_assets",
  "cacheKey": "dd-assets-1:0.6.4",
  "width": 4500,
  "height": 4500,
  "regions": [
    { "id": "hallowMid", "x": 1732.5, "y": 1795.5, "w": 975, "h": 975,
      "rotation": 0, "scaleX": 1, "scaleY": 1 }
  ]
}
```

| Field | Type | Description |
|---|---|---|
| `cacheKey` | string | Static asset cache key (see "Asset handshake"); `""` — older plugin |
| `width` / `height` | integer | Size of the `Map_Full` container (4500×4500) |
| `regions[].id` | string | Region identifier (matches `map_asset.id`) |
| `regions[].x` / `y` | number | Top-left corner of the region sprite's screen rectangle in a coordinate system with the origin at the top-left corner (x right, y down), in the same units as `width`/`height` |
| `regions[].w` / `h` | number | Size of the sprite's screen rectangle (`textureRect × sizeDelta/textureSize`; the slot `sizeDelta` equals `textureSize × 1.5`). The page stretches the sprite to this rectangle |
| `regions[].rotation` | number | `eulerZ` (all regions are `0`) |
| `regions[].scaleX` / `scaleY` | number | `localScale` (all regions are `1`) |

### `map_asset` — region sprite (game → page, once per region)

Built in [`StateSerializer.SerializeMapAsset`](../src/protocol/StateSerializer.cs:47).

```json
{ "v": 1, "type": "map_asset", "id": "hallowMid", "icon": "data:image/png;base64,…" }
```

| Field | Type | Description |
|---|---|---|
| `id` | string | Region identifier (links to `map_assets.regions[].id`) |
| `icon` | string | PNG data URL of the region sprite, ≤ 900 000 Base64 characters |

### `map_background` — map background (game → page, once, in chunks)

Built in
[`StateSerializer.SerializeMapBackgroundChunks`](../src/protocol/StateSerializer.cs:52). Sent
once when the map appears (and again after a reconnect), in the same block as `map_assets`.
Contains the parchment map background sprite (`map_incomplete` on `Map_Full`) at **full
resolution**. The background is stretched over the whole map, so downscaling would be noticeable;
to fit the line limit, its PNG data URL is not reduced but split into **chunks** (≤ 800 000
characters) — several `map_background` messages with `index`/`total`, which the page reassembles
in order.

```json
{ "v": 1, "type": "map_background", "index": 0, "total": 3, "data": "iVBORw0KGgo…" }
```

| Field | Type | Description |
|---|---|---|
| `index` | integer | Chunk number, `0 ≤ index < total` |
| `total` | integer ≥ 1 | Total number of chunks |
| `data` | string | Part of the background PNG data URL (printable ASCII characters); chunks joined in order give the full `data:image/png;base64,…` |

The page assembles the chunks into `map.background` and draws the background on the canvas in the
container coordinates `(0, 0, width, height)` **under** the region sprites, so it pans and scales
together with the map. The page also uses the background's PNG alpha as a fallback ragged-edge mask
on the map viewport when the journal `panel` sprite (`DarkPaperPanel`, the in-game `Map_MASK`
graphic) is unavailable; while the journal panel is available its alpha is the primary mask. If
neither sprite is available (older game version), the message is not sent and a rounded colour
fallback from the `--map-bg` token is shown. For compatibility, the legacy form with a single
`icon` field is also accepted. The background is part of the static assets, so it participates in
the `AssetsEqual` comparison.

### `map_landmarks` — location landmark layout (game → page, once)

Built in [`StateSerializer.SerializeMapLandmarks`](../src/protocol/StateSerializer.cs:57).
Sent once when the map appears (and again after a reconnect), in the same block as `map_assets`.
Contains only the layout — sprites are sent in separate `map_landmark` messages.

```json
{
  "v": 1,
  "type": "map_landmarks",
  "landmarks": [
    { "id": "LMRK_BELLTOWER", "name": "Belltower", "x": 1200.5, "y": 800.2, "w": 24, "h": 24,
      "rotation": 0, "scaleX": 1, "scaleY": 1 }
  ]
}
```

| Field | Type | Description |
|---|---|---|
| `landmarks[].id` | string | Stable landmark ID (`MapLandmark.mouseOverTooltip.titleKey`, e.g. `LMRK_BELLTOWER`); matches `map_landmark.id` and `map_state.openLandmarks[]` |
| `landmarks[].name` | string | Localized name (`DelusionTextFiles.GetText` or the fallback table) |
| `landmarks[].x` / `y` | number | Top-left corner of the landmark sprite's screen rectangle in a coordinate system with the origin at the top-left corner (x right, y down), in the same units as `map_assets.width`/`height` |
| `landmarks[].w` / `h` | number | Size of the landmark sprite's screen rectangle |
| `landmarks[].rotation` | number | `eulerZ` (landmarks are `0`) |
| `landmarks[].scaleX` / `scaleY` | number | `localScale` (landmarks are `1`) |

### `map_landmark` — landmark sprite (game → page, once per landmark)

Built in [`StateSerializer.SerializeMapLandmark`](../src/protocol/StateSerializer.cs:73).

```json
{ "v": 1, "type": "map_landmark", "id": "LMRK_BELLTOWER", "icon": "data:image/png;base64,…" }
```

| Field | Type | Description |
|---|---|---|
| `id` | string | Landmark identifier (links to `map_landmarks.landmarks[].id`) |
| `icon` | string | PNG data URL of the landmark sprite, ≤ 900 000 Base64 characters |

### `map_player_icon` — player marker sprite (game → page, once)

Built in
[`StateSerializer.SerializeMapPlayerIcon`](../src/protocol/StateSerializer.cs:113). Sent once when
the map appears (and again after a reconnect), in the same block as `map_assets`. Contains the
player marker sprite (`MapUserInterface.playerIcon`, a red square with a cross) and its size in
container coordinates. The page draws the sprite **centred** on the player position
(`player.south`/`west`) with size `w×h`, so the marker scales together with the map and the
location landmarks. If the sprite is unavailable (older game version), the message is not sent and
a fallback circle is drawn.

```json
{ "v": 1, "type": "map_player_icon", "icon": "data:image/png;base64,…", "w": 50, "h": 50 }
```

| Field | Type | Description |
|---|---|---|
| `icon` | string | PNG data URL of the player marker sprite, ≤ 900 000 Base64 characters |
| `w` / `h` | number > 0 | Marker size in container coordinates (`playerIconRect.sizeDelta`, parent `Map_Full`) |

### `map_state` — map state (game → page, on change and after a reconnect)

Built in [`StateSerializer.SerializeMapState`](../src/protocol/StateSerializer.cs:81).

```json
{
  "v": 1,
  "type": "map_state",
  "open": ["hallowMid", "hallowEast"],
  "openLandmarks": ["LMRK_BELLTOWER"],
  "player": { "south": 0.5618, "west": 0.5012 },
  "hasCompass": 1
}
```

| Field | Type | Description |
|---|---|---|
| `open` | array of strings | `id` of regions with `activeSelf = true` (visible on the map) |
| `openLandmarks` | array of strings | `id` of landmarks with `activeSelf = true` (visible on the map). Optional: an older plugin does not send it, and the page treats its absence as an empty list |
| `player.south` | number 0–1 | `GetPlayerMapPos.southPercentage` (fraction along the south axis) |
| `player.west` | number 0–1 | `GetPlayerMapPos.westPercentage` (fraction along the west axis) |
| `hasCompass` | integer | `MapUserInterface.hasCompass` (0/1) |

**Player position in container coordinates** (the same system as `regions[].x/y`):

```
x = (1 - west) × width
y = south × height
```

**Region rendering:** all regions have `Image.preserveAspect = true` and `type = Simple`, so the
sprite is fitted into the slot `(x, y, w, h)` preserving proportions (the natural size is taken
from the PNG). `south`/`west` are valid only after the map has been opened for the first time in
the session (before that they are `0`).

### `card_assets` — item card layout (game → page, once)

Built in [`StateSerializer.SerializeCardAssets`](../src/protocol/StateSerializer.cs:161).
Sent once when the card assets appear (and again after a reconnect). Contains only the list of
sprite ids — the sprites themselves are sent in separate `card_asset` messages.

```json
{
  "v": 1,
  "type": "card_assets",
  "cacheKey": "dd-assets-1:0.6.4",
  "sprites": [{ "id": "slot" }, { "id": "slot-active" }, { "id": "placeholder" }]
}
```

| Field | Type | Description |
|---|---|---|
| `cacheKey` | string | Static asset cache key (see "Asset handshake"); `""` — older plugin |
| `sprites[].id` | string | Card sprite identifier (matches `card_asset.id`): `slot`, `slot-active`, `placeholder`, `spell-placeholder`, `spell-locked` |

### `card_asset` — card sprite (game → page, once per sprite)

Built in [`StateSerializer.SerializeCardAsset`](../src/protocol/StateSerializer.cs:170).

```json
{ "v": 1, "type": "card_asset", "id": "slot", "icon": "data:image/png;base64,…" }
```

| Field | Type | Description |
|---|---|---|
| `id` | string | Sprite identifier (links to `card_assets.sprites[].id`) |
| `icon` | string | PNG data URL of the sprite, ≤ 900 000 Base64 characters |

Card identifiers (all are in-game UI sprites, extracted at runtime via
[`CardSpriteProvider`](../src/game-adapter/CardSpriteProvider.cs:1) and cached per game context):

| `id` | Game sprite | Purpose |
|---|---|---|
| `slot` | `DarkPaperHighlight` (70×70, Sliced) | inventory-card border (transparent interior with a thin border, so the paper panel shows through) |
| `slot-active` | `testButton_Selected` (70×70, Sliced) | sent for compatibility; the page no longer renders it (the active card keeps the `slot` border and overlays a `--quest-select` / `--quest-select-hi` red gradient highlight) |
| `placeholder` | `IconUsable` | empty item slot placeholder |
| `spell-placeholder` | `IconSpells` (`ICONS_25pix`, 25×25) | empty available spell slot placeholder |
| `spell-locked` | `EmblemCross` (`ICONS_40pix`, 40×40) | locked spell slot cross |

The `spell-placeholder` and `spell-locked` sprites are read from the spell grid (`Tab2_Spells`) on
the same equipment page. If a sprite is not found (older game version), the page falls back to
`placeholder` (for an empty slot) and to a JS-drawn cross (for a locked one).

### `journal_assets` — journal layout (game → page, once)

Built in [`StateSerializer.SerializeJournalAssets`](../src/protocol/StateSerializer.cs:161).
Sent once when the journal assets appear (and again after a reconnect). Contains only the layout —
sprites are sent in separate `journal_asset` messages. The `labels` object is kept for older pages;
current pages receive the localized captions dynamically via `journal_labels` and do not persist
them with the static assets.

```json
{
  "v": 1,
  "type": "journal_assets",
  "cacheKey": "dd-assets-1:0.6.4",
  "frameWidth": 413,
  "frameHeight": 336,
  "tabs": [{ "id": "backpack" }, { "id": "inventory" }, { "id": "player" }, { "id": "quest" }],
  "subtabs": [{ "id": "subtab-active" }, { "id": "subtab-completed" }, { "id": "subtab-map" }],
  "labels": { "spells": "Spells", "usables": "Usables" }
}
```

| Field | Type | Description |
|---|---|---|
| `cacheKey` | string | Static asset cache key (see "Asset handshake"); `""` — older plugin |
| `frameWidth` / `frameHeight` | number > 0 | Journal frame size (aspect ratio) |
| `tabs[].id` | string | Top tab identifier (matches `journal_asset.id`): `backpack` (Inventory tab), `inventory` (Resources / sword tab, kept for compatibility), `player` (Player / skull tab) and `quest` (Journal tab); optional for older plugins (missing → `[]`) |
| `subtabs[].id` | string | Journal sub-tab identifier: `subtab-active`, `subtab-completed`, `subtab-map` (matches `journal_asset.id`); optional for older plugins (missing → `[]`) |
| `labels.spells` / `labels.usables` | string | Legacy localized section captions; absent → empty strings (the page keeps its English fallback). Current plugins send `journal_labels` |

### `journal_labels` — localized section captions (game → page, on change and after a reconnect)

Built in [`StateSerializer.SerializeJournalLabels`](../src/protocol/StateSerializer.cs:173).
Sent whenever the game's selected language changes (the captions are re-resolved from the game
localization every tick) and after every reconnect. It is independent of the static asset cache:
a matching `assets_hello` that suppresses `journal_assets` never suppresses `journal_labels`, and
the page does not save the captions in IndexedDB.

```json
{ "v": 1, "type": "journal_labels", "labels": { "spells": "Заклинания", "usables": "Расходники" } }
```

| Field | Type | Description |
|---|---|---|
| `labels.spells` / `labels.usables` | string | Localized captions of the first tab's spell and usable sections; missing/non-string values become empty strings (the page keeps its English fallback) |

### `journal_asset` — journal sprite (game → page, once per sprite)

Built in [`StateSerializer.SerializeJournalAsset`](../src/protocol/StateSerializer.cs:184).

```json
{ "v": 1, "type": "journal_asset", "id": "frame", "icon": "data:image/png;base64,…" }
```

| Field | Type | Description |
|---|---|---|
| `id` | string | Sprite identifier: `frame`, a top tab id (`backpack`, `inventory`, `player`, `quest`), the active-tab variant `<tab-id>-active` (`backpack-active`, `inventory-active`, `player-active`, `quest-active`), a journal sub-tab id (`subtab-active`, `subtab-completed`, `subtab-map`), or a journal decor id (`panel`, `side-panel`, `title-bar`, `highlight`, `row`, `subtab-highlight`); the active-tab variants are optional for older plugins |
| `icon` | string | PNG data URL of the sprite, ≤ 900 000 Base64 characters |

### `quest_state` — quest journal (game → page, on change and after a reconnect)

Built in [`StateSerializer.SerializeQuestState`](../src/protocol/StateSerializer.cs:1). Sent when the
quest lists change and again after a reconnect. Mirrors the in-game quest journal: the active
quests (`!Task.isComplete`) and the completed quests (`Task.isComplete`), each in the game's list
order, with the localized title and the current/last stage description (TMP markup preserved).

```json
{
  "v": 1,
  "type": "quest_state",
  "available": true,
  "reason": null,
  "quests": [
    {
      "id": "mainQuest",
      "title": "Охота за Велой Каллозе",
      "description": "…отправиться в <#FF251A>Низовья</color>…<br><br>…",
      "icon": "data:image/png;base64,…"
    }
  ],
  "completed": []
}
```

| Field | Type | Description |
|---|---|---|
| `available` | bool | Whether the quest lists are readable |
| `reason` | string or `null` | Reason for unavailability |
| `quests[].id` | string | Game task id (`Task.taskID`) |
| `quests[].title` | string | Localized title (`Task.taskTitle`) |
| `quests[].description` | string | Current stage text (`Task.activeStage.stageDescription`) |
| `quests[].icon` | string | PNG data URL from `DelusionItemDatabase.ReturnSprite(Task.taskSpriteID)`; empty when missing |
| `completed[]` | array | Completed quests in game order, same record shape as `quests[]`; optional for older plugins (missing → `[]`) |

### `inventory_state` — Inventory → Useables (game → page, on change and after a reconnect)

Built in [`StateSerializer.SerializeInventoryState`](../src/protocol/StateSerializer.cs:1). Sent
when the usable-item inventory changes and again after a reconnect. Mirrors the game's
Journal → Inventory → Useables page: the items have
`item.item.itemCategory == ItemCategory.USEABLE`, filtered from
`DelusionInventory.instance.inventoryData.inventoryDataList` and sorted with the game's
`List<ItemInstance>.Sort` by rarity descending (unstable, so equal-rarity items keep the game's
order when the same sort is applied to the same filtered list). `instanceId`/`itemId` are NOT
unique — several stacks share them, so selection and commands use the list index.

```json
{
  "v": 1,
  "type": "inventory_state",
  "available": true,
  "reason": null,
  "version": 3,
  "items": [
    {
      "instanceId": "wine",
      "itemId": "wine",
      "name": "Грибное вино",
      "description": "Вино, сброженное из грибных спор. Очень ценное.\r\n\r\nГоворят, культисты Пэгута жалуют его за странные свойства, а во многих землях Союза его продажа запрещена.",
      "rarity": "Shroomweave",
      "amount": 4,
      "stackable": true,
      "icon": "data:image/png;base64,…"
    }
  ]
}
```

| Field | Type | Description |
|---|---|---|
| `available` | bool | Whether the inventory list is readable |
| `reason` | string or `null` | Reason for unavailability |
| `version` | integer ≥ 0 | Inventory snapshot version; increases only when the items change (and resets the snapshot order/guard) |
| `items[]` | array | Usable items in the game's display order; empty when unavailable |
| `items[].instanceId` | string | `ItemInstance.itemInstanceID` (may equal `itemId` and repeat across stacks) |
| `items[].itemId` | string | `ItemInstance.item.itemID` |
| `items[].name` | string | Localized name (`ReturnItemName`) |
| `items[].description` | string | Raw description (`ReturnItemDescription`): `\r\n` line breaks and `[[…]]` highlight markup, preserved as text |
| `items[].rarity` | string | `ItemInstance.rarity.ToString()` (`Poor`, `Common`, `Fine`, `Shroomweave`, …) |
| `items[].amount` | integer | Stack amount |
| `items[].stackable` | bool | `Item.isStackable` (missing in older data treated as `false`) |
| `items[].icon` | string or `null` | PNG data URL of the item sprite (`ItemInstance.ReturnItemSprite()`, ≤128×128) or `null` when unavailable |

An unavailable snapshot carries `available: false`, `reason`, `version: 0` (or a safe integer)
and an empty `items` array.

### `player_state` — Player / Character stats (game → page, on change and after a reconnect)

Built in [`StateSerializer.SerializePlayerState`](../src/protocol/StateSerializer.cs:242). Sent
when the Character stats change and again after a reconnect. Mirrors the in-game Journal →
Character → `Броня` page left panel: the three top cards (`armour`, `weapon1`, `weapon2`) and the
eight skill stats in visual row-major order (`attack`, `defence`, `lockpick`, `agility`, `lore`,
`casting`, `charm`, `barter`). Each entry carries the localized `name` (`CharStatSlot.contextTitle`)
and raw `description` (`contextString`, TMP markup preserved), the integer `value`, the text
`color` as `#RRGGBB` and the PNG `icon` data URL (or `null` when unavailable).

```json
{
  "v": 1,
  "type": "player_state",
  "available": true,
  "reason": null,
  "version": 2,
  "cards": [
    { "id": "armour", "name": "Броня", "description": "Показатель Брони, зависящий от надетой одежды и экипировки. Снижает урон от вражеских атак.",
      "value": 40, "color": "#FFEB04", "icon": "data:image/png;base64,…" },
    { "id": "weapon1", "name": "Урон один", "description": "Полный урон оружия в этой ячейке. Складывается из навыка Атаки и базового урона самого оружия.",
      "value": 18, "color": "#FFFFFF", "icon": "data:image/png;base64,…" },
    { "id": "weapon2", "name": "Урон два", "description": "Полный урон оружия в этой ячейке. Складывается из навыка Атаки и базового урона самого оружия.",
      "value": 30, "color": "#FFFFFF", "icon": "data:image/png;base64,…" }
  ],
  "stats": [
    { "id": "attack", "name": "Атака", "description": "Повышает урон от любого физического оружия.",
      "value": 30, "color": "#FF0000", "icon": "data:image/png;base64,…" }
  ]
}
```

| Field | Type | Description |
|---|---|---|
| `available` | bool | Whether the Character stats are readable |
| `reason` | string or `null` | Reason for unavailability |
| `version` | integer ≥ 0 | Snapshot version; increases only when availability/content changes |
| `cards[]` | array of 3 | Armour, weapon 1, weapon 2 cards in that order |
| `stats[]` | array of 8 | Skill stats in row-major order: attack, defence, lockpick, agility, lore, casting, charm, barter |
| `cards[].id` / `stats[].id` | string | Stable identifier (`armour`, `weapon1`, `weapon2`, `attack`, `defence`, `lockpick`, `agility`, `lore`, `casting`, `charm`, `barter`) |
| `name` / `description` | string | Localized name and description from `CharStatSlot.contextTitle` / `contextString` |
| `value` | integer | Displayed value: `Stat.GetValue()` for armour/skills; equipped item's `ReturnStatValue()` for weapon cards |
| `color` | string | `#RRGGBB` game value colour: `#FFEB04` (buffed), `#FF0000` (reduced), `#FFFFFF` (normal; always for weapons) |
| `icon` | string or `null` | PNG data URL (`EmblemArmour`, `Icon*` static icons, equipped item `ReturnItemSprite()`, or `IconWeapons` fallback), `null` when unavailable |

An unavailable snapshot carries `available: false`, `reason`, `version: 0` (or a safe integer) and
empty `cards`/`stats` arrays.

### `assets_hello` — asset handshake (page → game)

Sent by the page **once per connection**, right after the `connected` status (again on every new
connection). Tells the game which static assets the page already has in its cache, so the game does
not extract and resend them. Parsed in
[`AssetsHello.TryParse`](../src/protocol/AssetCache.cs:83).

```json
{ "v": 1, "type": "assets_hello", "cacheKey": "dd-assets-1:0.6.4", "have": ["map", "cards"] }
```

| Field | Type | Description |
|---|---|---|
| `cacheKey` | string | Key under which the page stores the assets (`""` — no cache) |
| `have` | array of strings | Asset groups actually present in the cache for this key: `map`, `journal`, `cards` |

`have: []` (or a missing field) means the page cannot skip any group — the game sends everything
as usual. An empty `cacheKey` (`""`) will not match the game key, so the transfer is guaranteed
too. Parsing is tolerant of field order, whitespace and unknown fields; limits — line ≤ 4096
characters, ≤ 16 `have` elements, group name ≤ 32 characters.

### `command` — slot and inventory command (page → game)

Built in [`app.js`](../packages/dreaddelusion/page/app.js:3), parsed in
[`UseCommand`](../src/protocol/UseCommand.cs:7). Interaction with an item card is **two-step**,
with a spell card — **one-step**:

- **`quick_select`** — the first tap on an inactive item card: makes the slot the game's current
  quick slot (a game effect, without using the item);
- **`quick_use`** — a tap on an already active item card: uses the item in the current slot;
- **`spell_select`** — a tap on a spell card: makes the slot the game's current spell quick slot
  (`CharacterStats.spellQuickSlot`), without casting (MVP — slot selection only);
- **`inventory_use`** — the second tap on the active Inventory → Useables card: uses that
  inventory item immediately (`DelusionPlayerActions.UseItemFromInv`), bypassing the game's
  confirmation dialog. The first tap is local selection and sends no command.

```json
{
  "v": 1,
  "type": "command",
  "command": "quick_use",
  "requestId": "…",
  "index": 2,
  "itemId": "throwableKnife",
  "instanceId": "…",
  "stateVersion": 7,
  "expiresAtMs": 1797753000000
}
```

| Field | Type | Description |
|---|---|---|
| `command` | string | `quick_select` (make an item slot active), `quick_use` (use the item), `spell_select` (make a spell slot active) or `inventory_use` (use an inventory Useables item) |
| `requestId` | string | Unique request identifier (for deduplication and the reply) |
| `index` | integer | Quick/spell slot index 0–5, or for `inventory_use` the item's index in `inventory_state.items` (0–1023) |
| `itemId` | string | Expected game identifier |
| `instanceId` | string | Expected instance identifier |
| `stateVersion` | integer ≥ 0 | Version of the snapshot the command is based on (`quickSlots.version` for items, `spellSlots.version` for spells, `inventory.version` for inventory items) |
| `expiresAtMs` | integer | Unix time in ms; after expiry the command is rejected |

**Plugin-side validation** ([`UseCommand.TryParse`](../src/protocol/UseCommand.cs:7)):
`v == 1`, `type == "command"`, `command` is `quick_select`, `quick_use`, `spell_select` or
`inventory_use`, non-empty `requestId`/`itemId`/`instanceId`, `index` in the range 0–5 (0–1023 for
`inventory_use`), `stateVersion ≥ 0`. If `expiresAtMs` is absent, "now + 5 s" is substituted.

**Replay protection** ([`CommandDeduplicator`](../src/protocol/UseCommand.cs:29)): at most 32
unique `requestId`s per 10 seconds; a repeated `requestId` is rejected. The command queue is
limited to 32 elements.

### `command_result` — command result (game → page)

Built in [`CompanionRuntime.Process`](../src/application/CompanionRuntime.cs:24).

```json
{ "v": 1, "type": "command_result", "requestId": "…", "ok": true, "reason": null }
```

| Field | Type | Description |
|---|---|---|
| `requestId` | string | Identifier of the original command |
| `ok` | bool | Whether the action was performed successfully |
| `reason` | string or `null` | Rejection reason (`"rejected"`) |

On `ok:false` the page rolls the optimistic highlight back to the game's actual active slot: for
`quick_select` — [`rollbackSelection`](../packages/dreaddelusion/page/inventory-view.js:211), for
`spell_select` — [`rollbackSpellSelection`](../packages/dreaddelusion/page/inventory-view.js:221).
This way the card row does not stay out of sync with the game if the command is rejected.

### `dd_status` — status (reserved)

The page can accept a `dd_status` message with the status `loading` / `ready` / `unavailable` (see
[`protocol.js`](../packages/dreaddelusion/page/protocol.js:8)), but the current plugin **does not
send** it. The type is kept for compatibility.

## Asset handshake

The game cache key is `AssetCache.Generation + ":" + PluginVersion` (e.g. `dd-assets-1:0.6.4`).
`Generation` (`dd-assets-1`) is incremented when the extraction logic or the asset set changes;
`PluginVersion` is the current plugin version, so **updating the companion automatically
invalidates the page cache**. The key is sent in every `map_assets`/`journal_assets`/`card_assets`
message and echoed back by the page in `assets_hello`.

The game skips extracting and sending a group if `assets_hello.cacheKey` matches its key and the
group is in `have`. Dynamic state (`map_state`, `dd_state`, `journal_labels`) is still always sent,
so the localized section captions follow the game language even when the journal sprites come from
the page cache.

**Repeated hello (page hot reload, DEBUG builds).** In DEBUG plugin builds, a second
`assets_hello` on the same bridge connection (the WebView reloaded while the game link stayed
open) makes the plugin forget its dynamic publish caches, so the next tick re-sends `dd_state`,
`map_state`, `journal_labels`, `quest_state`, `inventory_state` and `player_state` to the new page.
The static asset groups in `have` remain honored and are not re-extracted or resent. Release builds
compile this path out.

**Grace period.** After connecting, the game waits 1500 ms for `assets_hello`. If it does not
arrive within that time, the page is considered "old" and the assets are sent as before. When
`assets_hello` is received, the decision is made immediately. The handshake state is reset when
the connection epoch changes (`ConnectionEpoch`), i.e. on every reconnect.

| Side | Behaviour |
|---|---|
| Old page (does not send `assets_hello`) | The grace period expires → full asset transfer |
| Old plugin (does not send `cacheKey`) | The page cannot skip the transfer; the cache is stored under `""`, which will not match the game key → full transfer |

## Page-side validation

[`DDProtocol.parse`](../packages/dreaddelusion/page/protocol.js:68) returns one of the kinds:

| Kind | When |
|---|---|
| `error` | Invalid JSON, wrong version, type/range violation |
| `ignore` | Unknown `type` or unknown status |
| `status` | Valid `dd_status` |
| `state` | Valid `dd_state` |
| `map_assets` | Valid `map_assets` |
| `map_asset` | Valid `map_asset` |
| `map_background` | Valid `map_background` |
| `map_landmarks` | Valid `map_landmarks` |
| `map_landmark` | Valid `map_landmark` |
| `map_player_icon` | Valid `map_player_icon` |
| `map_state` | Valid `map_state` |
| `journal_assets` | Valid `journal_assets` |
| `journal_labels` | Valid `journal_labels` |
| `journal_asset` | Valid `journal_asset` |
| `card_assets` | Valid `card_assets` |
| `card_asset` | Valid `card_asset` |
| `quest_state` | Valid `quest_state` |
| `inventory_state` | Valid `inventory_state` |
| `player_state` | Valid `player_state` |

`dd_state` checks: `seq` — a safe integer ≥ 0; `play` — bool; `quickSlots.version` — a safe
integer; `slots` — an array of 6 elements; `activeIndex` — `null` or 0–5; `icon` — only
`data:image/png;base64,…` (external URLs are rejected). The `resources` field is not parsed or
validated.

`spellSlots` is parsed the same way as `quickSlots`
([`parseSpellSlots`](../packages/dreaddelusion/page/protocol.js:134)): `available` — bool,
`version` — a safe integer, `slots` — an array of 6 elements, `activeIndex` — 0–5,
`availableCount` — an integer 0–6. A missing field is treated as "old plugin" (spell cards
unavailable), not as an error.

Map checks: `map_assets` — `width`/`height` finite and > 0, `regions[]` with a non-empty `id` and
finite `x/y/w/h` (`w/h > 0`), `rotation`/`scaleX`/`scaleY`; `map_asset` — a non-empty `id` and
`icon` (the same format as slot icons); `map_background` — `index`/`total` (integers,
`0 ≤ index < total`) and a non-empty `data` of printable ASCII characters (or the legacy `icon` of
the same format as icons); `map_player_icon` — `icon` (the same format as slot icons) and finite
`w`/`h` (`> 0`); `map_state` — `open` an array of strings, `player.south`/`west` numbers 0–1,
`hasCompass` 0/1.

Card checks: `card_assets` — `sprites` an array of records with a non-empty `id`; `card_asset` — a
non-empty `id` and `icon` (the same format as slot icons).

Quest checks: `quest_state` — `available` boolean; when `false` the message is accepted with
`quests: []`, `completed: []` and an optional string `reason`; when `true`, `quests` is an array of
records with a non-empty `id`, string `title`/`description` and an optional PNG data URL `icon`
(empty or absent → `""`; any other non-empty value is rejected); `completed` is validated the same
way and is optional for older plugins (missing → `[]`).

Inventory checks: `inventory_state` — `available` boolean; when `false`, `reason` is an optional
string, `version` is absent/0 or a non-negative safe integer, and `items` is returned empty;
when `true`, `version` is a non-negative safe integer and `items` is an array of records with
string `instanceId`/`itemId`/`name`/`description`/`rarity`, safe integer `amount`, optional
boolean `stackable` (missing → `false`) and optional PNG data URL `icon` (empty/invalid → `null`).
A missing `inventory_state` (older plugin) leaves the page's default unavailable snapshot.

Player checks: `player_state` — `available` boolean; when `false`, optional string `reason` and
optional non-negative safe integer `version` (else 0) are accepted with empty lists; when `true`,
`version` is a non-negative safe integer, `cards` has exactly 3 records and `stats` exactly 8,
each with non-empty string `id`, string `name`/`description`, safe integer `value`, string `color`
matching `#RRGGBB` and optional PNG data URL `icon` (missing/invalid → `null`). A missing
`player_state` leaves the page's default unavailable snapshot.

The `cacheKey` field in `map_assets`/`journal_assets`/`card_assets` is optional: its absence or a
non-string value is treated as `""` (older plugin), not as an error.

Landmark checks are **lenient** (they do not drop the frame): `map_landmarks` — `landmarks` is
optional; a record with a non-empty `id`, finite `x/y/w/h` (`w/h > 0`) and finite
`rotation`/`scaleX`/`scaleY` is accepted, otherwise it is skipped; `name` is optional (defaults to
an empty string). `map_landmark` — a non-empty `id` and `icon` (the same format as slot icons). In
`map_state`, `openLandmarks` is optional and non-string elements are dropped.

## Versioning

The `v` field fixes the protocol version. On a mismatch the message is rejected and the page shows
"Protocol error or incompatible version". For backward compatibility, the absence of `quickSlots`
or `spellSlots` is treated as "old plugin" (the corresponding slots are unavailable), not as an
error.

## Examples

A full set of message examples is in
[`preview/sample.txt`](../packages/dreaddelusion/preview/sample.txt:1). It is used by the offline
page test.
