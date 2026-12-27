# Dread Delusion Companion

A companion for [DroidDeck](https://github.com/Droid-Deck/DroidDeck): it renders the **Dread
Delusion** journal on the device's bottom screen — the usable-item inventory, item and spell
cards and the world map — and lets you select and use inventory and quick-slot items by touch.

The package consists of two parts:

- **game plugin** (C#/.NET 6, BepInEx 6 IL2CPP + Harmony) — reads the game state and executes
  commands on the Unity main thread;
- **page** (vanilla JS in the DroidDeck WebView) — draws the inventory, item and spell cards and
  the map, and sends commands.

Both parts communicate over a local TCP connection using JSON lines.

![Companion page on the bottom screen](dreaddelusion.png)

## Features

- **Inventory tab (Useables)**: the first top tab (the game's backpack icon) mirrors the in-game
  Journal → Inventory → Useables page: a 4-column grid of usable item cards on the left and the
  selected item's name, icon and description on the right, both columns backed by the game's
  `DarkPaperPanel` paper sprite `panel`. Items come from the inventory's `ItemCategory.USEABLE`
  entries sorted exactly as the game (`List<T>.Sort` by rarity descending); duplicate instance
  ids are distinguished by list index. Tapping a card selects it (red highlight inside the game
  card border); tapping the already active card uses the item immediately (`inventory_use`)
  without the game's "Use item?" confirmation dialog. The description keeps the game's `[[…]]`
  red highlights and line breaks.
- **Six item quick slots**: name, rarity, amount and an **icon** (extracted from a Unity sprite
  and sent as a PNG data URL) on the game's inventory-card border (`DarkPaperHighlight`, transparent
  interior so the paper panel shows through, no CSS fill or outline) with the game's inventory icon
  scale and outlined amount; the active slot keeps that border and is highlighted with the red
  gradient background (brighter centre) sampled from the game's selected slot.
- **Six spell slots**: slots above the "Casting" skill are locked (cross), empty ones show a
  placeholder, occupied ones show the spell icon; the active slot keeps the same card border and is
  highlighted the same way.
- **Resources tab backing**: the Resources tab (sword) uses the same game paper sprite
  (`DarkPaperPanel`) as the quest panels, stretched across the frame opening and clipped to its
  rounded corners so it never spills past the frame. The top tab row carries four tabs using the
  game's neutral (`* neutral`) and separate active (`* selected`) sprites, in the game's order —
  **Inventory** (backpack, first and default), **Resources** (sword), **Player** (skull) and
  **Journal** (goblet).
- **Player stats tab**: the third top tab (skull) mirrors the in-game Journal → Character →
  `Броня` page: the three top cards (armour, weapon 1 damage, weapon 2 damage) above the eight
  skill stats (attack, defence, lockpick, agility, lore, casting, charm, barter) in the left
  panel. Each cell shows only the game icon and the integer value coloured by the game's rule
  (yellow `#FFEB04` when buffed, red `#FF0000` when reduced, white otherwise); equipped weapon
  cards use the equipped item's `ReturnItemSprite()` icon and `ReturnStatValue()` value.
  Tapping any of the 11 cells selects it locally (no game command) and shows the localized name,
  icon and description in the right detail panel, laid out like the Inventory tab. The values
  are read cheaply on every game tick and `player_state` is published only on change.
- **Journal sub-tabs**: the Journal main tab (goblet) carries the game's sub-tab row under the
  top tabs — **Active quests**, **Completed quests** and **Map** — placed and painted with the
  game's own sprites (selected: `DarkPaperPanel_Highlight` without an outer frame; unselected:
  `DarkPaperButton_Disabled`; icons `IconQuest` / `IconQuestComplete` / `IconMap`). The top tabs
  use the game's neutral (`* neutral`) sprites, and the current tab swaps to the game's separate
  active (`* selected`) sprite, matching the top screen exactly. The journal
  content backing (paper panel / map) is layered above the sub-tab row and covers its lower edge,
  as in the game. The journal opens on the Map sub-tab, as in the game (`Select`).
- **Quests**: active and completed quest lists (game icon + title, in game order) on the left and
  the selected quest's title and stage description (with the game's red highlight markup) on the
  right. Tapping a quest updates the highlight and description in place without rebuilding the
  list or jumping its scroll position. The panel art, tab icons, sub-tab icons and background
  textures come from the game.
- **Map**: the third journal sub-tab with the in-game map — discovered areas, their relative
  layout, location landmarks and the player position; areas are revealed gradually, as in the
  game, and the ragged map edge is the game's `DarkPaperPanel` (`Map_MASK`) alpha used as a CSS
  mask with the map background alpha as fallback.
- **Inventory use by touch (two steps)**: the first tap on a card selects it locally in the
  companion (red highlight and details); the second tap on the active card sends
  `inventory_use` with the item's list index and inventory version, and the plugin calls the
  game's `UseItemFromInv` directly (no confirmation dialog).
- **Item use by touch (two steps)**: the first tap on a quick-slot card sends `quick_select` (the slot
  becomes current), the second tap on the active card sends `quick_use`; the plugin validates the
  state and invokes the game action on the main thread.
- **Spell selection by touch (one step)**: a tap on a spell card sends `spell_select` (the slot
  becomes the current spell quick slot).
- **Game font**: the page reads the UI font (Alagard LT) from the game files at runtime, merges
  its touching scanline rectangles into clean glyph contours (so no thin antialiasing seam crosses
  the letters) and caches the repaired font.
- **Command feedback**: the result (`ok`/`rejected`) is returned to the page.
- **Auto-reconnect**: on a disconnect the connection is restored and the last snapshot is replayed.
- **Token authentication**: the first line of the connection is a secret from the environment.
- **Fault tolerance**: malformed messages are ignored, read errors do not crash the game.

## Technologies

| Layer | Technology |
|---|---|
| Game plugin | C# / .NET 6 (`net6.0`), BepInEx 6 IL2CPP, HarmonyLib, Il2CppInterop |
| Game | Unity IL2CPP (Dread Delusion), launched via Wine/Box64 in DroidDeck |
| Transport | TCP `127.0.0.1:20001`, line framing (LF), UTF-8 |
| Protocol | JSON (`System.Text.Json`), version `v: 1` |
| Icons | pixel extraction from a Unity texture, PNG (zlib), Base64 data URL |
| Page | vanilla JS (no frameworks), WebView Chromium 109 |
| Page API | `window.droiddeck` (DroidDeck companion API) |
| Tests | console .NET projects + Node.js script |

## Architecture

```
┌──────────────────────────── DroidDeck (Android) ────────────────────────────┐
│  CompanionWebPage (WebView)                                                 │
│    page/  protocol.js · state-store.js · resource-view.js · map-view.js ·   │
│           player-view.js · bridge-client.js                                 │
│         ▲ window.droiddeck.onMessage            window.droiddeck.send ▼     │
│  CompanionBridge (TCP server 127.0.0.1:20001, lines, token)                 │
└───────────────────────────────────┬─────────────────────────────────────────┘
                                    │ TCP, UTF-8, one JSON per line
┌───────────────────────────────────┴─────────────────────────────────────────┐
│  Dread Delusion (Unity IL2CPP, Wine/Box64)                                  │
│    BepInEx 6 + Harmony                                                      │
│      CompanionPlugin ── Harmony postfix ── DelusionStats.SlowUpdate         │
│                      └─ Harmony postfix ── DelusionPlayerActions.Update     │
│      CompanionRuntime ── TcpLineClient ── StateSerializer                   │
│      DreadDelusionV1Reader ── QuickSlotSpriteProvider ── PngEncoder         │
│                            ├─ PlayerSnapshotProvider                        │
│                            └─ MapSpriteProvider ── MapLayout                │
└─────────────────────────────────────────────────────────────────────────────┘
```

More details: [`docs/architecture.md`](docs/architecture.md).

## Quick start

### Building the plugin

The build needs BepInEx and Unity base libraries, pinned in
[`deps.lock.json`](deps.lock.json) and downloaded with their `sha256` checked, plus interop
assemblies generated once per game version from your game files.

```sh
python3 companion/tools/fetch-deps.py                    # BepInEx + unity-libs into companion/.deps/
dotnet build companion/src/DreadDelusionCompanion.csproj -c Release
```

Generating the interop assemblies, and the full steps, are in
[`docs/development.md`](docs/development.md#dependencies-companiondeps).

Result: `companion/src/bin/Release/DreadDelusionCompanion.dll`. Copy it into the package:

```sh
cp companion/src/bin/Release/DreadDelusionCompanion.dll \
   companion/packages/dreaddelusion/game/BepInEx/plugins/DreadDelusionCompanion/
```

### Building the package (`.ddcompanion`)

A `.ddcompanion` is a zip of the package folder that DroidDeck imports: `companion.json`, `page/`
and `game/`. `preview/` and dotfiles are left out. Pack it after the plugin DLL is copied into the
package:

```sh
python3 companion/tools/pack.py
# → companion/dist/dread-delusion-ds-0.10.0.ddcompanion
```

The file name is `<id>-<version>` from [`companion.json`](packages/dreaddelusion/companion.json:1),
so bump `version` before packing a release. Another package folder or output directory:

```sh
python3 companion/tools/pack.py companion/packages/dreaddelusion --out companion/dist
```

The archive is what players import in DroidDeck (Packages → import) and what a catalog entry points
at. To publish it, attach the file to a tagged release and add an entry to
[DroidDeck-Companions](https://github.com/Droid-Deck/DroidDeck-Companions/blob/main/CONTRIBUTING.md)
with its `url`, `sha256` and `size`.

### Installing on the device

The package copies the `game/` files into the game folder according to the `install.files` rules
in [`companion.json`](packages/dreaddelusion/companion.json:1) and **installs BepInEx 6 IL2CPP
be.794 itself**: `install.downloads` downloads the official archive, verifies its `sha256` and
unpacks it into `windows_content`. If BepInEx 6 IL2CPP is already installed, the download is
skipped (`ifMissing`). There is no need to install BepInEx manually.

`install.files` also drops [`game/BepInEx/config/BepInEx.cfg`](packages/dreaddelusion/game/BepInEx/config/BepInEx.cfg:1)
into `windows_content/BepInEx/config/`: it turns the BepInEx console window off
(`[Logging.Console] Enabled = false`, logs still go to `BepInEx/LogOutput.log`) and keeps the
`[IL2CPP]` settings the device needs (`UnityBaseLibrariesSource` points at the official Unity base
libraries URL; `ScanMethodRefs` and `PreloadIL2CPPInteropAssemblies` are off). Interop generation
stays enabled, so a clean install builds the assemblies on the first launch. BepInEx fills in every
other key with its default.

### Running and verifying

The plugin loads automatically. Check `BepInEx/LogOutput.log`:

```
[Info : BepInEx] Loading [Dread Delusion Companion 0.6.4]
[Info :Dread Delusion Companion] Resource adapter installed; waiting for a loaded region.
```

## What DroidDeck sets up

When the package is enabled for Dread Delusion (Steam appid `1574240`), DroidDeck:

- copies the plugin into the game folder — `game/BepInEx/plugins/DreadDelusionCompanion` →
  `windows_content/BepInEx/plugins/DreadDelusionCompanion` (`install.files`);
- installs **BepInEx 6 IL2CPP be.794** from its [official release](https://builds.bepinex.dev/projects/bepinex_be/794/BepInEx-Unity.IL2CPP-win-x64-6.0.0-be.794%2B54792c7.zip),
  pinned by `sha256`, unpacked into `windows_content` (`install.downloads`); skipped if
  `windows_content/BepInEx/core/BepInEx.Unity.IL2CPP.dll` is already there (`ifMissing`);
- drops `game/BepInEx/config/BepInEx.cfg` into `windows_content/BepInEx/config/` (console off,
  `[IL2CPP]` settings for interop generation);
- sets the launch environment `WINEDLLOVERRIDES=winhttp=n,b` (`install.env`).

The `WINEDLLOVERRIDES` override is required: BepInEx's doorstop proxy is a `winhttp.dll` placed in
the game folder, but Wine loads its own built-in `winhttp.dll` first, so without the override the
proxy never runs and the plugin never loads. `n,b` tells Wine to prefer the native (game-folder)
`winhttp.dll` and fall back to the built-in one. No `exe` or `args` changes are needed — the game
still starts through its own executable.

Turning the package off removes the files it wrote and the launch environment.

## Protocol (brief)

One message is one JSON line. The first line of the connection is the token.

**Game → page** — state snapshot:

```json
{"v":1,"type":"dd_state","seq":42,"play":true,
 "quickSlots":{"available":true,"activeIndex":2,"version":7,"reason":null,
   "slots":[{"instanceId":"…","itemId":"throwableKnife","name":"Throwable Knife","rarity":"Poor","amount":67,"stackable":true,"icon":"data:image/png;base64,…"},null,null,null,null,null]},
 "spellSlots":{"available":true,"activeIndex":1,"availableCount":4,"version":3,"reason":null,
   "slots":[null,{"instanceId":"…","itemId":"spellHome","name":"Return Home","rarity":"Poor","amount":1,"stackable":false,"icon":"data:image/png;base64,…"},null,null,null,null]}}
```

**Page → game** — quick-slot command (`quick_select` — make the slot active,
`quick_use` — use the item):

```json
{"v":1,"type":"command","command":"quick_use","requestId":"…","index":2,
 "itemId":"throwableKnife","instanceId":"…","stateVersion":7,"expiresAtMs":1797753000000}
```

**Game → page** — command result:

```json
{"v":1,"type":"command_result","requestId":"…","ok":true,"reason":null}
```

**Game → page** — map (layout once, sprites one per region, state on change):

```json
{"v":1,"type":"map_assets","width":4500,"height":4500,"regions":[{"id":"hallowMid","x":1732.5,"y":1795.5,"w":975,"h":975,"rotation":0,"scaleX":1,"scaleY":1}]}
{"v":1,"type":"map_asset","id":"hallowMid","icon":"data:image/png;base64,…"}
{"v":1,"type":"map_state","open":["hallowMid","hallowEast"],"player":{"south":0.5618,"west":0.5012},"hasCompass":1}
```

**Game → page** — inventory Useables (replaced on change and after reconnect):

```json
{"v":1,"type":"inventory_state","available":true,"reason":null,"version":3,
 "items":[{"instanceId":"wine","itemId":"wine","name":"Mushroom Wine",
   "description":"Wine brewed from <#FF251A>mushroom spores</color>.<br><br>Very valuable.",
   "rarity":"Shroomweave","amount":4,"stackable":true,"icon":"data:image/png;base64,…"}]}
```

**Game → page** — player Character stats (three cards + eight stats, replaced on change and after
a reconnect; every item carries its localized name/description, integer value, `#RRGGBB` colour
and PNG icon):

```json
{"v":1,"type":"player_state","available":true,"reason":null,"version":2,
 "cards":[{"id":"armour","name":"Броня","description":"Показатель Брони, …","value":40,"color":"#FFEB04","icon":"data:image/png;base64,…"},
   {"id":"weapon1","name":"Урон один","description":"Полный урон оружия …","value":18,"color":"#FFFFFF","icon":"data:image/png;base64,…"},
   {"id":"weapon2","name":"Урон два","description":"Полный урон оружия …","value":30,"color":"#FFFFFF","icon":"data:image/png;base64,…"}],
 "stats":[{"id":"attack","name":"Атака","description":"Повышает урон …","value":30,"color":"#FF0000","icon":"data:image/png;base64,…"}]}
```

**Game → page** — quest journal (active and completed lists, replaced on change and after reconnect):

```json
{"v":1,"type":"quest_state","available":true,"reason":null,
 "quests":[{"id":"mainQuest","title":"…","description":"…<#FF251A>…</color>…","icon":"data:image/png;base64,…"}],
 "completed":[]}
```

**Page → game** — using an inventory item (`inventory_use`, sent by the second tap on the active
card, with `index` — the item's index in `inventory_state.items` — and `stateVersion` =
`inventory.version`):

```json
{"v":1,"type":"command","command":"inventory_use","requestId":"…","index":0,
 "itemId":"wine","instanceId":"wine","stateVersion":3,"expiresAtMs":1797753000000}
```

Full description: [`docs/protocol.md`](docs/protocol.md), map — [`docs/map.md`](docs/map.md),
quests — [`docs/quests.md`](docs/quests.md), inventory — [`docs/inventory.md`](docs/inventory.md),
player stats — [`docs/player.md`](docs/player.md).

## Performance

The companion is designed not to affect the game's frame rate:

- **icon cache** — PNG encoding is done once per item and reused (LRU, keyed by the identity of
  the sprite/texture and its `updateCount`);
- **structural comparison** — a snapshot is published only on a real state change;
- **update rate** — a snapshot is sent only on change, immediately (latest-wins, no rate window);
  reading on every game tick is cheap because icons are cached;
- **event-driven transport** — at rest the thread does not poll the socket every 16 ms but sleeps
  until data arrives;
- **smooth rendering** — the page interpolates the resource bar width per frame, mirroring the
  in-game UI behaviour, so the bar moves smoothly even with discrete snapshots;
- **incremental rendering** — when only resources change, the quick slots are not recreated.

Measured frame pacing with the companion enabled: **0.5–0.7 % frames out of rhythm** (30 s
window).

## Tests

```sh
dotnet run --project companion/tests/TransportTests.csproj -c Release   # transport, protocol, comparison
dotnet run --project companion/tests/SpriteCacheTests.csproj -c Release # icon cache
dotnet run --project companion/tests/QuestTests.csproj -c Release       # active quests, icons, comparer, serializer
dotnet run --project companion/tests/InventoryTests.csproj -c Release   # inventory Useables, sorting, use command, publisher
dotnet run --project companion/tests/PlayerTests.csproj -c Release      # player Character stats, icons, colours, publisher
node companion/packages/dreaddelusion/preview/test-page.cjs             # page
node companion/packages/dreaddelusion/preview/test-font.cjs             # game font (IndexedDB cache)
```

## Documentation

| Document | Contents |
|---|---|
| [`docs/architecture.md`](docs/architecture.md) | Components, data flow, lifecycle |
| [`docs/protocol.md`](docs/protocol.md) | Message format, fields, validation, versions |
| [`docs/game-adapter.md`](docs/game-adapter.md) | Harmony hooks, state reading, command execution |
| [`docs/map.md`](docs/map.md) | Map: in-game structure, sprite extraction, protocol, rendering |
| [`docs/quests.md`](docs/quests.md) | Quests tab: data source, icons, protocol, layout, tests |
| [`docs/inventory.md`](docs/inventory.md) | Inventory tab: Useables data source, sorting, use command, layout, tests |
| [`docs/player.md`](docs/player.md) | Player stats tab: Character stats, equipped weapons, colours, protocol, layout, tests |
| [`docs/performance.md`](docs/performance.md) | Optimizations and measurements |
| [`docs/development.md`](docs/development.md) | Build, tests, installation, debugging |

## Repository structure

```
companion/
  src/                         # game plugin (C#)
    CompanionPlugin.cs         # BepInEx entry point, Harmony patches
    application/               # CompanionRuntime: command queue, publishing
    domain/                    # state models and comparison
    game-adapter/              # game reading, icons, PNG
    protocol/                  # serialization and command parsing
    transport/                 # TCP client
  packages/dreaddelusion/      # companion package
    companion.json             # manifest
    page/                      # page (JS)
    game/                      # files to install into the game (DLL)
    preview/                   # offline page tests
  tools/pack.py                # builds dist/<id>-<version>.ddcompanion
  dist/                        # packed .ddcompanion files (git-ignored)
  tests/                       # console tests
  docs/                        # documentation
```

## Tested on

An **AYN Thor** with **Dread Delusion 1.3.7** (Steam appid `1574240`, buildid `25907859`,
Unity 2022.3.60f1).

## Credits and licenses

This project is MIT licensed — see [`LICENSE`](LICENSE).

The package carries only this project's own plugin (`DreadDelusionCompanion.dll`); no third-party
mod is redistributed. BepInEx 6 IL2CPP is downloaded from its official release at install time, not
shipped in the package.

- **BepInEx 6** — LGPL-2.1, by the BepInEx Team.
- **HarmonyLib (0Harmony)** — MIT, by Andreas Pardeike.
- **Il2CppInterop** — MIT, by the BepInEx Team.
- **Dread Delusion** is a game by Lovely Hell Place / DreadXP; this is an unofficial companion and
  ships no game assets.

## Limitations

- On the first launch after installation BepInEx generates interop assemblies, so startup may
  take longer; if the plugin does not appear in the log, launch the game again.
- Installing the package requires internet: BepInEx is downloaded from `builds.bepinex.dev` and
  verified by `sha256`; after installation the game works offline.
- Disabling the package removes the BepInEx files it installed, but the `BepInEx/interop`,
  `BepInEx/config` and logs generated at runtime remain; for a full cleanup delete the `BepInEx`
  folder.
- The companion targets **Dread Delusion** (Steam appid `1574240`) and specific game types
  (`DelusionStats`, `DelusionEquipment`, `DelusionPlayerActions`). Another game needs its own
  adapter.
- The `quick_use` command uses the **current** active slot: if the requested item is not active,
  the plugin switches the slot via `DelusionEquipment.SwitchItem` and verifies the result. The
  `quick_select` command makes the slot current without using the item (the first tap on a card).
- The Quests journal shows active quests (`Task.isComplete == false`) and completed quests
  (`Task.isComplete == true`) in the game's list order on their respective sub-tabs, with the
  current stage description and the game's quest icon. The journal sub-tabs mirror the game:
  Active quests, Completed quests, Map (the default sub-tab, as when the journal opens).
- The Inventory tab shows `ItemCategory.USEABLE` items sorted like the game's Useables page
  (rarity descending, same `List.Sort` permutation for equal rarities). Selection is by list
  index because several stacks share the same `instanceId`/`itemId`; the second tap uses the
  item through `DelusionPlayerActions.UseItemFromInv`.
- The Player stats tab shows the game's Character → `Броня` page: armour and the eight skill stats
  use `CharacterStats` `Stat.GetValue()` with the game's good/bad/normal colour rule; the two
  weapon cards use the equipped items' `ReturnStatValue()` and `ReturnItemSprite()`. Localized
  names/descriptions are read from the game's `CharStatSlot` components after refreshing the 11
  slots once per game context. Selecting a stat is local-only (no game command).
- Icons are limited to 128×128 pixels; larger sprites are not sent.
- Map sprites larger than the transport line limit are downscaled; the map shows discovered
  regions, location landmarks and the player position.
- The WebView is Chromium 109: newer web APIs are unavailable.
