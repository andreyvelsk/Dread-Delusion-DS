# Performance

The goal is that the companion must not affect the game's frame rate. Below are the measures
taken, the measurements and a known pitfall.

## Optimization measures

### 1. Icon cache

The most expensive operation is icon extraction: copying the texture, synchronously reading pixels
from the GPU, PNG compression and Base64. Previously this was done on every slot read for every
occupied slot.

Now the result is cached in [`QuickSlotSpriteProvider`](../src/game-adapter/QuickSlotSpriteProvider.cs:6):

- the key is the identity of the `Sprite`/`Texture`, `Texture.updateCount` and the rectangle;
- an LRU of 64 entries;
- temporary errors are not cached;
- cleared on a context/region change or unload.

Re-reading the same item performs no GPU work and does not encode a PNG.

### 2. Structural snapshot comparison

Previously the slot version increased on every read, and the slot array was compared by reference —
so the full snapshot was serialized and sent constantly, even without changes.

Now [`ResourceSnapshotComparer`](../src/domain/ResourceSnapshotComparer.cs:3) compares snapshots by
content (resources, slots, active slot, reason), and
[`CompanionRuntime.Publish`](../src/application/CompanionRuntime.cs:31) does not serialize or send
identical states. The slot version increases only on a real change.

### 3. Incremental rendering

[`resource-view.js`](../packages/dreaddelusion/page/resource-view.js:11) recreates the quick slots
only when the slot data, version or handler changes. When only resources change, the slot DOM is
not touched.

### 4. Transport

- Snapshot publishing is **latest-wins**: only the last snapshot is kept, intermediate ones are not
  accumulated.
- Sending happens on a background thread; the game thread is not blocked on socket writes.
- The connection is **event-driven**: a separate task reads incoming lines with a blocking
  `ReadAsync`, another task sends on a signal. There is no fixed polling every 16 ms anymore — at
  rest the thread sleeps.
- A snapshot is sent **immediately on change** — without an artificial rate window. This way the
  page gets the freshest values for smoothing.

### 5. Update rate: only on change

Game data changes slowly, so a snapshot is sent **only on change** — without a forced rate limit:

- [`CompanionPlugin.OnStats`](../src/CompanionPlugin.cs:44) reads the state on every game tick
  (`SlowUpdate`). Reading is cheap: icons are cached and identical snapshots are not serialized.
- [`CompanionRuntime.Publish`](../src/application/CompanionRuntime.cs:36) does not serialize
  identical snapshots (structural comparison).
- [`TcpLineClient`](../src/transport/TcpLineClient.cs:1) keeps only the last snapshot
  (latest-wins) and sends it immediately; when the queue overflows, intermediate frames are not
  accumulated.
- The protocol does not change: the page already ignores a `seq` not greater than the last one, so
  number gaps are safe.

### 6. Map cache

The map region sprites and layout are static for a game context, so they are extracted **once** and
cached ([`MapSpriteProvider`](../src/game-adapter/MapSpriteProvider.cs:17)); on every tick only the
`activeSelf` of the regions and the player position are read. Assets (`map_assets` + `map_asset`)
are sent once (and after a reconnect), the state (`map_state`) — only on change. Large sprites are
downscaled to fit the transport line limit. More details: [`map.md`](map.md).

### 7. Smooth bar rendering (page)

Resource values arrive in **discrete steps** — on the game tick. In the game itself the bars look
smooth because the UI interpolates them per frame; the companion previously assigned the `.fill`
width instantly, which made the movement jerky.

[`resource-view.js`](../packages/dreaddelusion/page/resource-view.js:11) smooths the displayed
width towards the last target value via `requestAnimationFrame` (exponential approach, ~12 units/s).
The first frame and the absence of data are applied instantly, so on load the bar does not "slide
in" from zero. This reproduces the in-game UI behaviour and makes the bar smooth even with rare or
collapsed snapshots.

### 8. Static asset cache (page)

Static assets (map, journal, cards) are the heaviest part of the exchange: the map is ~4 MB Base64,
which the game extracts from Unity (reading `Texture2D` from the GPU + `PngEncoder`) and sends over
TCP on **every** page reload. Now the page stores them in IndexedDB
([`asset-cache.js`](../packages/dreaddelusion/page/asset-cache.js:1)) and on reload hydrates the
store from the cache before connecting — the map, journal and cards are drawn instantly, without
waiting for the network.

What is saved:

- **Re-extracting sprites from Unity** — when the key matches, the game calls
  `ReadMap`/`ReadJournal`/`ReadCards` with `includeAssets: false`, and the providers (`TryRead`) do
  not touch `Texture2D`/`PngEncoder`; only the dynamics are read (player position, compass, open
  regions).
- **TCP transfer of ~4 MB Base64** on every page reload — the group is not sent if the page
  reported it in `assets_hello.have` for the current key.

Cost:

- **One IndexedDB write** (~4 MB) with a ~750 ms debounce per message series and a forced flush on
  `pagehide`; the record is always overwritten, so the store does not grow.
- **Sanity limit of 20 MiB**: if the total size is exceeded, the `map` group is dropped.
- **`QuotaExceededError`**: one `clear()` attempt + a retry write, otherwise a silent failure — the
  cache is best-effort, the page works as before.

Item/spell icons (`dd_state.quickSlots.slots[].icon`) are still **not cached**: they are dynamic
(depend on the inventory) and arrive in every snapshot.

## Measurements

Frame pacing was measured with the `pacing` command (30 s window) on an AYN Thor device, Dread
Delusion via Wine/Box64. "Frames out of rhythm" are frames with an interval greater than 16 ms.

| Configuration | FPS | Frames out of rhythm | Share | Spikes |
|---|---|---|---|---|
| Companion + `dd-diag` | 57.1 | 61 | 3.6 % | 33/50/66 ms |
| Companion + `dd-diag` (repeat) | 58.3 | 28 | 1.6 % | 33/50/66 ms |
| **Companion only** | 59.5 | 9 | **0.5 %** | 33 ms |
| **Companion only (repeat)** | 59.5 | 9 | **0.5 %** | 33 ms |
| **Companion only (final)** | 59.4 | 13 | **0.7 %** | 33 ms |
| **Companion + map (open)** | 59.7 | 1–5 | **0.1–0.3 %** | 33 ms |

Conclusion: with the companion enabled the share of frames out of rhythm is **0.5–0.7 %**, with the
map open — **0.1–0.3 %**; there are no long spikes. The map does not drop the FPS.

## Pitfall: the `dd-diag` diagnostic plugin

The plugin [`tools/diag-plugin/`](../../tools/diag-plugin/DiagPlugin.cs:1) (`dd-diag`) patches the
same `DelusionStats.SlowUpdate` and on the main thread:

- every second collects a full JSON with the **entire inventory** (44 items) and sends it over TCP;
- every 5 seconds writes **44+ lines** of inventory to the log (file I/O).

This causes noticeable stutters: **1.6–3.6 %** frames out of rhythm with 50/66 ms spikes.
Re-enabling `dd-diag` reproducibly brings the regression back.

**Recommendation:** keep `dd-diag` disabled during normal play. If it is needed for diagnostics —
enable it only for the duration of the measurements. To disable: move `dd-diag.dll` from
`BepInEx/plugins/` to another folder (e.g. `BepInEx/plugins-disabled/`).

## How to measure

```sh
tools/game-control/ddctl.sh pacing
```

To compare configurations, measure the same scenes and the same duration, and also check for
foreign plugins in `BepInEx/plugins/`.
