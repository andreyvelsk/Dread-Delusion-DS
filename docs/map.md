# Map

The companion shows the Dread Delusion in-game map on a separate bottom-screen tab: discovered
areas, their relative layout and the player position. The map matches the in-game one — areas are
revealed gradually, and as soon as the map updates in the game, the companion updates too.

The approach is **runtime sprite extraction** (as for item icons): the plugin reads the `Image`
sprites of the map regions and their `RectTransform` layout, sends them to the page, and the page
assembles the map from them on a canvas.

## Map structure in the game

The map is a composite of UI sprites, not a single texture. The data source is `MapUserInterface`,
available via `DelusionBooks.instance.mapUI` (not `null` even when the journal is closed).

| Entity | Meaning |
|---|---|
| `mapFullTransform` (`Map_Full`) | Map container, `sizeDelta = (4500, 4500)` |
| `Image` on `Map_Full` | Map background sprite `map_incomplete` (terracotta parchment with torn edges) |
| `mapPanel` (`Map_MASK`) | Map mask/backing container, parent of `Map_Full` (`Map_Full < Map_MASK < MainPanel`); its `Image` uses `DarkPaperPanel` (150×150, journal asset `panel`) — the dark paper mask graphic |
| 17 region `GameObject`s | `hallowMid/West/East/South`, `endlessNorth/Mid/South`, `clockworkNorth/Mid/South`, `endgameNE/NW/SE/SW`, `pwyllNorth/East/West` |
| Region `Image` | Region sprite (`sprite`/`texture`/`textureRect`) |
| Region `activeSelf` | Whether the region is open (visible on the map) |
| `landmarkParent` (`LandmarksParent`) | Location landmark container (47 children: 31 "map landmark" + 16 "region landmark") |
| Landmark `Image` | Landmark sprite (`sprite`/`texture`/`textureRect`, 150×150 texture) |
| `MapLandmark.mouseOverTooltip.titleKey` | Stable landmark ID (e.g. `LMRK_BELLTOWER`) |
| Landmark `activeSelf` | Whether the landmark is open (visible on the map) |
| `hasCompass` | Whether the compass is present (0/1) |
| `GetPlayerMapPos.southPercentage` / `westPercentage` | Player position as fractions 0–1 |
| `playerIcon` (`GameObject`) / `playerIconRect` (`RectTransform`) | Player marker sprite (a red square with a cross) and its size (`sizeDelta = 50×50`, parent `Map_Full`) |

Facts established by the probe build:

- **Separate textures per region** (not a shared atlas): 650×650, 900×900 or 1500×1500. The sprite
  is a sub-rectangle `textureRect` inside its own texture.
- `packed = false`, `packingRotation = None` — **there are no rotations or packed atlases**.
- Region `RectTransform`: `anchorMin = anchorMax = (0,1)`, `pivot = (0.5,0.5)`, `eulerZ = 0`,
  `localScale = (1,1,1)`, `sizeDelta = texture size × 1.5` (975 / 1350 / 2250).
- **The open-state source is the region `GameObject`'s `activeSelf`.** `MapUserInterface.areaList`
  and `DelusionRegions.GetCurrentlyActiveMasterRegions()` are empty on the verified save and do not
  reflect the state.
- `activeSelf` is filled by the game in `MapUserInterface.OnEnable → RefreshData()` when the map is
  **opened**; before the first opening all regions are inactive. The companion calls `RefreshData()`
  itself (once per context after the save loads), so the map is visible before the in-game map is
  opened.
- Regions are children of intermediate containers (e.g. `Hallow_MapItems`), not of `Map_Full`
  directly, so the region centre is taken in the container's local space
  (`container.InverseTransformPoint`), not from the region's `anchoredPosition`.
- `hasCompass` and `GetPlayerMapPos` are valid **only after the map has been opened for the first
  time in the session**; before that they are `0`.
- **Ragged map edge** — in the hierarchy `Map_Full < Map_MASK < MainPanel`, `Map_MASK` is
  `DelusionCharPanels.mapPanel`; its `Image` uses `DarkPaperPanel` (150×150, Tiled) and acts as a
  Unity mask over `Map_Full` (its alpha clips the map), with the dark paper as the backing. This is
  the source of the ragged map contour in game, not `map_incomplete`'s own torn edge; the sprite is
  already delivered to the page as journal asset `panel`.

## Location landmarks

Besides regions and the player marker, the companion shows **landmarks of discovered locations**
(sanctuary, bandit tower, cartographer's tent, etc.): the landmark sprite, name and coordinates.
The scale and placement mirror the native in-game map; a landmark may be in an area where the map
tile is not yet revealed (in an "empty" spot). **Only open** landmarks are shown (from
`map.openLandmarks`); undiscovered landmarks, whose layout and sprite are still sent, remain
hidden. Tapping a landmark slightly enlarges its sprite (with an animation) and shows a caption
with its name next to it.

Facts established by the probe build:

- **The list source is the children of `MapUserInterface.landmarkParent`** (`LandmarksParent`, 47
  items = 31 "map landmark" + 16 "region landmark"). The `landmarks` array (`Image[]`, 32) is a
  subset with a duplicate `Landmark_Emberian`; `landmarkList`/`areaList`/`ReturnHallowMapList()`
  are empty.
- **Landmark ID** — `MapLandmark.mouseOverTooltip.titleKey` (a stable key, e.g. `LMRK_BELLTOWER`,
  always available).
- **Name** — `DelusionTextFiles.instance.GetText(titleKey)` (the localization manager). Works for
  **all** landmarks (active and inactive) **before the map is opened**. The fallback is a static
  `titleKey → name` table of 47 entries (another localization/game version).
- **Open state** — the landmark `GameObject`'s `activeSelf` (as for regions); read even with the
  map closed after the first opening.
- **Layout** — direct children of `LandmarksParent` inside `Map_Full`; `anchorMin = anchorMax =
  (0,1)`, `pivot = (0.5,0.5)`, `localScale = (1,1,1)`, `eulerZ = 0`. The centre is taken in the
  container's local space (`container.InverseTransformPoint`), as for regions.
- **Sprite** — `Image.sprite` + `texture` 150×150 + `textureRect`; `packed = false`, no rotation.
- **`RegionMapLandmark`** is absent on the UI landmarks (`mapLandmarkTag`/`isLandmark` are
  unavailable).

## Backend (plugin)

### Sprite and layout extraction

[`MapSpriteProvider`](../src/game-adapter/MapSpriteProvider.cs:17) — the map counterpart of
[`QuickSlotSpriteProvider`](../src/game-adapter/QuickSlotSpriteProvider.cs:6):

1. [`TryRead`](../src/game-adapter/MapSpriteProvider.cs:47) returns a `MapSnapshot` with the cached
   assets and the current open state.
2. [`TryGetAssets`](../src/game-adapter/MapSpriteProvider.cs:54) on first access (or a game context
   change) walks the 17 regions, finds the `Image` for each, extracts the pixels and computes the
   layout. The map background and the player marker sprite are extracted there too (see below). The
   result is cached by `contextId`.
   [`ReadBackground`](../src/game-adapter/MapSpriteProvider.cs:100) reads the `map_incomplete`
   sprite from the `Image` on `Map_Full` (`mapFullTransform`) and encodes it at full resolution via
   `PngEncoder` (no downscale; split into chunks on send); if the sprite is unavailable, the
   background is empty (the page uses a colour fallback).
   [`ReadPlayerIcon`](../src/game-adapter/MapSpriteProvider.cs:137) reads the sprite from the
   `Image` on `MapUserInterface.playerIcon` and its size from `playerIconRect.sizeDelta`; if the
   sprite is unavailable, the marker is empty (the page draws a fallback circle).
3. [`TryReadRegion`](../src/game-adapter/MapSpriteProvider.cs:93) takes the `sprite`, reads the
   pixels via [`SpritePixelReader`](../src/game-adapter/SpritePixelReader.cs:11), encodes a PNG and
   computes the rectangle via [`MapLayout.Compute`](../src/game-adapter/MapLayout.cs:18).
4. [`ReadOpen`](../src/game-adapter/MapSpriteProvider.cs:78) reads each region's `activeSelf` on
   every tick — this is a cheap operation.

Pixel extraction is shared with item icons: [`SpritePixelReader.TryRead`](../src/game-adapter/SpritePixelReader.cs:13)
copies the texture into a `RenderTexture`, reads the `textureRect` and returns RGBA top-down. Unlike
icons, **there is no 128×128 limit**.

### Location landmark extraction

[`MapLandmarkProvider`](../src/game-adapter/MapLandmarkProvider.cs:26) — the `MapSpriteProvider`
counterpart for landmarks:

1. [`TryRead`](../src/game-adapter/MapLandmarkProvider.cs:97) on first access (or a context change)
   walks the children of `landmarkParent`, reads each landmark's sprite via
   [`SpritePixelReader`](../src/game-adapter/SpritePixelReader.cs:13), computes the rectangle via
   [`MapLayout.Compute`](../src/game-adapter/MapLayout.cs:18), and reads the ID and name. The result
   is cached by `contextId`; duplicates by `Id` are dropped.
2. The ID is `MapLandmark.mouseOverTooltip.titleKey`; the name is
   `DelusionTextFiles.instance.GetText(titleKey)` with a fallback table of 47 entries.
3. [`ReadOpen`](../src/game-adapter/MapLandmarkProvider.cs:104) reads the open state **live** from
   the children of `landmarkParent` on every tick (each active landmark's `activeSelf` and
   `titleKey`), exactly like [`MapSpriteProvider.ReadOpen`](../src/game-adapter/MapSpriteProvider.cs:103)
   does for the regions. It does not depend on the extracted assets, so the open state is still
   reported when the page already holds the static assets (`includeAssets:false`) and the provider
   cache was never populated.
4. The sprite is encoded via [`MapSpriteProvider.EncodeBounded`](../src/game-adapter/MapSpriteProvider.cs:144)
   (the same 900 000 Base64 character limit, downscale when exceeded).

### Layout

[`MapLayout.Compute`](../src/game-adapter/MapLayout.cs:18) converts the region centre (in the
container's local space, Unity y-up) into a rectangle with the origin at the **top-left corner**
(x right, y down):

```
x = centerX + width/2  - w/2
y = height/2 - centerY - h/2
```

This system matches the page's canvas system.

The sprite's screen rectangle is computed as `textureRect.size × sizeDelta / textureSize` offset by
`textureRect` inside the texture (the slot `sizeDelta` equals `textureSize × 1.5`): the game
displays the whole region texture on the slot, so the sprite sits in its place inside the texture,
not at the centre of the slot. This is exactly what gives all regions a uniform scale and makes the
roads/river line up at the seams.

### Domain model

[`MapSnapshot`](../src/domain/MapSnapshot.cs:56) combines the static and dynamic parts:

- static — the container `Width`/`Height`, the [`MapRegionAsset`](../src/domain/MapSnapshot.cs:20)
  list (id, PNG data URL, rectangle, rotation, scale), the
  [`MapLandmarkAsset`](../src/domain/MapSnapshot.cs:38) list (id, localized name, PNG data URL,
  rectangle, rotation, scale) and the map background `Background` (PNG data URL `map_incomplete`);
- dynamic — `Open` (id of open regions), `OpenLandmarks` (id of open landmarks), `South`/`West`
  (player position), `HasCompass`.

[`MapSnapshotComparer`](../src/domain/MapSnapshotComparer.cs:8) compares the parts **separately**:
[`AssetsEqual`](../src/domain/MapSnapshotComparer.cs:10) — the static part (regions and landmarks by
record equality, including base64), [`StateEquals`](../src/domain/MapSnapshotComparer.cs:21) — the
dynamic part. This allows sending the assets once and the state only on change.

### State reading

[`DreadDelusionV1Reader.ReadMap`](../src/game-adapter/DreadDelusionV1Reader.cs:108) is called from
the same `SlowUpdate` hook as resource reading:

1. Takes `DelusionBooks.instance.mapUI`; if `null` — returns `null`.
2. **Once per context** (after the save loads, `currentMasterRegion != 0`) calls
   `MapUserInterface.RefreshData()` — the same method the game calls from `OnEnable` when the map
   is opened. It activates the `activeSelf` of already open regions, so the companion shows the map
   **before** the in-game map is opened for the first time. The call is guarded by `try/catch` and
   limited to three attempts; if the method is unavailable, the previous behaviour is kept (regions
   appear after the map is opened).
3. Reads the cached assets and the region open state via `MapSpriteProvider`.
4. Reads the cached landmarks via `MapLandmarkProvider` (cached by `contextId`, like the regions)
   and their open state **live** from the game objects (independent of the asset cache).
5. Finds `GetPlayerMapPos` (`FindObjectOfType`) and reads `southPercentage`/`westPercentage`.
6. Reads `hasCompass`.

Every game field read is wrapped in `try/catch`.

**Important:** the map sprite cache is **not** cleared when the region is not yet loaded.
Previously `Read` with `currentMasterRegion == 0` called `ClearContext()`, which also cleared the
map cache, so the sprites were re-extracted on every tick until the save loaded. Now this path
calls [`ClearQuickSlots`](../src/game-adapter/DreadDelusionV1Reader.cs:21) (clears only the slot
icon cache), and the map cache lives until a real context change or an explicit reset.

### Publishing and reconnect

[`CompanionRuntime.PublishMap`](../src/application/CompanionRuntime.cs:58) publishes the map:

- **`map_assets`** (region layout) — once, when the map appears and **again after a reconnect**
  (the connection epoch `TcpLineClient.ConnectionEpoch` is compared).
- **`map_asset`** (region sprite) — one message per region, in the same block.
- **`map_background`** (map background, `map_incomplete`) — once, in the same block, if the sprite
  is available; sent at full resolution and split into several chunk messages (`index`/`total`).
- **`map_player_icon`** (player marker sprite + size) — once, in the same block, if the sprite is
  available.
- **`map_landmarks`** (landmark layout) — once, in the same block as `map_assets`.
- **`map_landmark`** (landmark sprite) — one message per landmark.
- **`map_state`** (region/landmark open state + position) — on change and **again after a
  reconnect**, so a reloaded page restores the open regions/landmarks and position instead of
  showing "Open the map in the game".

Map messages go through the transport queue (`Send`), so they do not evict the last `dd_state`.

## Protocol

The protocol version stays `1`; three new `type`s are added (full description in
[`protocol.md`](protocol.md)):

| Message | When | Contents |
|---|---|---|
| `map_assets` | once (+ after a reconnect) | `width`, `height`, `regions[]` (layout without sprites) |
| `map_asset` | once per region | `id`, `icon` (PNG data URL) |
| `map_background` | once (+ after a reconnect), in chunks | `index`, `total`, `data` (a chunk of the `map_incomplete` background PNG data URL) |
| `map_player_icon` | once (+ after a reconnect) | `icon` (player marker PNG data URL), `w`, `h` (size in container coordinates) |
| `map_landmarks` | once (+ after a reconnect) | `landmarks[]`: `id`, `name`, `x`, `y`, `w`, `h`, `rotation`, `scaleX`, `scaleY` |
| `map_landmark` | once per landmark | `id`, `icon` (PNG data URL) |
| `map_state` | on change (+ after a reconnect) | `open[]`, `openLandmarks[]`, `player{south,west}`, `hasCompass` |

The layout and sprites are split into different messages because the total payload of all 17
sprites (~4 MB Base64) exceeds the DroidDeck line limit (1 MiB).

## Page

### Parsing and storage

[`DDProtocol.parse`](../packages/dreaddelusion/page/protocol.js:68) parses and validates the map
types: [`parseMapAssets`](../packages/dreaddelusion/page/protocol.js:12),
[`parseMapAsset`](../packages/dreaddelusion/page/protocol.js:26),
[`parseMapBackground`](../packages/dreaddelusion/page/protocol.js:54),
[`parseMapLandmarks`](../packages/dreaddelusion/page/protocol.js:35),
[`parseMapLandmark`](../packages/dreaddelusion/page/protocol.js:49),
[`parseMapPlayerIcon`](../packages/dreaddelusion/page/protocol.js:55),
[`parseMapState`](../packages/dreaddelusion/page/protocol.js:56). Checks: `v == 1`; container
sizes > 0; region rectangles finite and positive; `icon` — only `data:image/png;base64,…` and
≤ 900 000 characters; `open` — an array of strings; `player.south/west` — numbers 0–1;
`hasCompass` — 0/1. Landmark parsing is **lenient**: an invalid record is skipped, and a
missing/empty `landmarks` is treated as "no landmarks" (compatibility with an older plugin);
`openLandmarks` is optional and non-string elements are dropped.

[`DDStore`](../packages/dreaddelusion/page/state-store.js:3) stores the map separately from the
resource snapshot: the layout, sprites by `id`, background, open state and position arrive in
independent messages **in any order** and are merged into a single `map` object referenced by every
published state. A sprite that arrives before the layout is stored by `id` and not lost. Landmarks
are stored in `map.landmarks` (layout), `map.landmarkSprites` (sprites by `id`) and
`map.openLandmarks` (open state), the map background — in `map.background`, and the player marker
sprite — in `map.playerIcon` (`{icon, w, h}`) — also independently and in any order.

### Tab and rendering

The page is split into the "Resources" and "Map" tabs
([`index.html`](../packages/dreaddelusion/page/index.html:19)); switching is in
[`app.js`](../packages/dreaddelusion/page/app.js:14). When switching to "Map",
[`DDMapView.render`](../packages/dreaddelusion/page/map-view.js:193) is called, because a hidden
canvas has zero size.

[`DDMapView`](../packages/dreaddelusion/page/map-view.js:1) draws the map on a canvas:

- the map container (`#map-box`) occupies the **entire area** of the tab content; its ragged edge
  reproduces the in-game `Map_MASK` silhouette: the alpha of the game's `DarkPaperPanel` sprite
  (journal asset `panel`, forwarded by `DDJournalView` via `DDMapView.setPanelSprite`) is applied
  as a CSS mask on `#map-box` (`-webkit-mask-image` / `mask-image` set at runtime, stretched with
  `mask-size: 100% 100%`, `mask-repeat: no-repeat`, `mask-mode: alpha`; both prefixed and standard
  properties are set for the Chromium 109 WebView). The mask is fixed to the viewport, works at any
  viewport size/aspect, survives re-renders and tab switches, and disables the fallback
  `border-radius` clip (`#map-box.map-masked`). The same panel sprite also backs the map canvas
  (dark paper visible through the torn edge); while masked the backing colour is `--panel`. If the
  journal panel sprite is unavailable, the map background's alpha (`map_incomplete`) is used as a
  fallback mask; if neither is available, the mask is cleared and the previous rounded rectangular
  map with the `--map-bg` fallback colour is shown. The status line is shown only on an error
  ("Map unavailable") and is hidden entirely when there is no message (so as not to leave a dark
  strip at the bottom);
- the map background (`map_background`, sprite `map_incomplete`) is drawn in the container
  coordinates `(0, 0, width, height)` **under** the regions, so it pans and scales together with
  the map; the background arrives at full resolution, split into chunks (see "Size limits"); if the
  sprite has not arrived, the colour fallback `--map-bg` is visible;
- the map opens zoomed in (see "Zoom and pan"), and pan and zoom move freely over the whole
  backing — both over open and not-yet-revealed areas;
- for each region from `map.regions` whose `id` is in `map.open` and for which a sprite exists, the
  image is stretched to the rectangle `(x,y,w,h)` — this is the sprite's screen rectangle computed
  by the plugin. The game displays the whole region texture on the slot, so the sprite sits in its
  place inside the texture, not at the centre of the slot. Previously the sprite was fitted into
  the slot by aspect — for regions with a different `textureRect` aspect the scale came out
  different, and the roads/river did not line up at the seams (problem 3);
- **landmarks are drawn independently** of whether the region under them is open (a landmark may be
  in an "empty" spot): for each landmark from `map.landmarks` whose `id` is in `map.openLandmarks`
  and for which a sprite exists in `map.landmarkSprites`, the image is stretched to its rectangle.
  Undiscovered landmarks (not in `map.openLandmarks`) are not drawn, even though their
  layout/sprite are present;
- on top, the player marker is drawn — the game sprite `map_player_icon` (a red square with a
  cross), centred on the player position with size `w×h` in container coordinates (the same scale
  as the map and landmarks); until the sprite arrives, a fallback circle is drawn.

### Player position

The player position in container coordinates (the same system as the regions):

```
playerX = (1 - west) * width
playerY = south * height
```

The marker is not drawn while `(south, west) == (0, 0)` — before the map is opened for the first
time in the session the position is invalid.

The marker is the **game sprite** `MapUserInterface.playerIcon` (a red square with a cross), not a
drawn circle. The plugin extracts the sprite and its size (`playerIconRect.sizeDelta`, parent
`Map_Full`, so the size is already in container coordinates — `50×50`) and sends them in the
`map_player_icon` message. The page draws the sprite **centred** on the player position with size
`w×h` in container coordinates, so the marker scales together with the map and the location
landmarks (a landmark is `150×150`, the marker is `50×50`). Until the sprite arrives (or in an
older game version), the previous golden circle is drawn.

### Zoom and pan

[`DDMapView`](../packages/dreaddelusion/page/map-view.js:1) supports wheel zoom
([`zoomAt`](../packages/dreaddelusion/page/map-view.js:114)) and pinch, and pan by dragging. Limits:
`zoom ∈ [1, 6]`. The base scale (`zoom = 1`) makes the backing **cover** the map area (cover, not
contain), so **the minimum zoom does not let the map shrink below the backing** — empty space never
appears around the parchment. Pan is constrained so the backing does not move away from the canvas
edges.

The initial scale is `INITIAL_ZOOM` (`5`, slightly below the maximum), so the map opens already
zoomed in, with a readable region, rather than fitted entirely. The view is reset to the initial
one only on a **new map snapshot** (first load or a context change); re-rendering the same snapshot
(state updates, tab switching) preserves the user's zoom and pan.

### Landmark tap

A tap (a single press without a movement greater than the `TAP_SLOP` threshold, see
[`handleTap`](../packages/dreaddelusion/page/map-view.js:285)) converts the screen point into
container coordinates and selects the nearest **open** landmark whose rectangle (with a small
margin in screen pixels) contains the point. On a hit the landmark is activated **immediately**: its
sprite grows slightly to `LANDMARK_ACTIVE_SCALE` (×1.1) with a short ease-out animation
([`animateActive`](../packages/dreaddelusion/page/map-view.js:100), without an outline ring) and a
caption with the name appears next to it. **The viewport does not change — the tap does not zoom
the map.** The caption is drawn in **screen pixels** (the transform is reset to `dpr`), so it is
readable at any zoom, and is always placed **to the right** of the icon, flush with its edge
(without searching for a position or flipping left); vertically it is bounded by the canvas edges.
A miss deselects **immediately** — the caption disappears at that moment, and the landmark sprite
smoothly returns to its normal scale. The `TAP_SLOP` threshold distinguishes a tap from a pan.

## Size limits

The total original of all 17 sprites is ~15 MB Base64, so:

- the layout and sprites go in **different messages** (the same for landmarks: `map_landmarks`
  separately from `map_landmark`);
- each sprite is downscaled ([`PixelResampler.Downscale`](../src/game-adapter/PixelResampler.cs:11),
  box filter) to ≤ 900 000 Base64 characters
  ([`EncodeBounded`](../src/game-adapter/MapSpriteProvider.cs:144)). The limit was raised from
  350 000 (at which **all** regions were downscaled, ×2–×4) almost to the DroidDeck line limit
  (1 MiB), so small and medium regions go at full resolution, and large ones (`endgameSE`
  ~1496×1143, `clockworkMid` ~812×1331) are reduced less. Landmark sprites are small (150×150
  texture) but are encoded by the same `EncodeBounded` with the same limit.
- the **map background** (`map_incomplete`) goes at **full resolution** without downscaling
  ([`ReadBackground`](../src/game-adapter/MapSpriteProvider.cs:100) encodes the sprite directly via
  `PngEncoder`), because it is stretched over the whole map and downscaling would be noticeable. To
  fit the line limit, its data URL is split into **chunks**
  ([`StateSerializer.SerializeMapBackgroundChunks`](../src/protocol/StateSerializer.cs:1), ≤ 800 000
  characters each) — several `map_background` messages with `index`/`total`, which the page
  reassembles.

## Performance

- The sprites and layout are extracted **once** per game context and cached; on every tick only the
  regions' `activeSelf` and the player position are read.
- `map_assets`/`map_asset` are sent once (and after a reconnect); `map_state` — only on change.
- Measured frame pacing with the map open: **0.1–0.3 % frames out of rhythm** (30 s window) — the
  map does not drop the FPS. See [`performance.md`](performance.md).

## Tests

| Test | What it checks |
|---|---|
| [`MapTests`](../tests/MapTests.cs:1) | Layout, resampler, size limit, comparison (including the background), serialization (including chunked `map_background` — a chunk fits the line limit and is reassembled, `map_landmarks`/`map_landmark`), provider (including the background) |
| [`ReaderTests`](../tests/ReaderTests.cs:1) | The map sprite/landmark cache survives an unloaded region; a context change resets it |
| [`RuntimeTests`](../tests/RuntimeTests.cs:1) | `map_assets`/`map_background`/`map_landmarks` and `map_state` are re-sent after a reconnect |
| [`test-page.cjs`](../packages/dreaddelusion/preview/test-page.cjs:1) | Parsing of `map_*` (including the background, landmarks and player marker), store order-independence, rendering (background, sprite stretched to the region rectangle, landmarks, player marker sprite instead of the fallback circle, ragged `#map-box` mask from the journal panel / background / rounded fallback), tap → zoom + caption |

## Limitations

- The data was obtained on one device and game version; field names may differ in other versions
  (every read is guarded by `try/catch` + `logOnce`).
- Regions are activated by calling `MapUserInterface.RefreshData()` once per context; if in another
  game version the method is renamed/unavailable, the map will again appear only after the in-game
  map is opened (the previous behaviour).
- `hasCompass` and `GetPlayerMapPos` are valid only after the map is opened for the first time in
  the session.
- `areaList`/`landmarkList`/active regions are empty on the verified save and are not used.
- Zoom/pan were not verified on the device by injecting multi-touch gestures (`adb shell input`
  cannot pinch); the transform math is covered by the offline test.
- The ragged mask relies on CSS masking (`-webkit-mask-image` for Chromium 109, plus the standard
  `mask-image`); if the mask sprite cannot be decoded, the page falls back to the rounded
  rectangular map.
- Location landmarks are sent (see the "Location landmarks" section); the source is the children of
  `landmarkParent`, the ID is `titleKey`, the name is `DelusionTextFiles.GetText` with a fallback
  table. On the verified save 14 of 47 landmarks are open.

## Related documents

- Message format: [`protocol.md`](protocol.md)
- Working with the game: [`game-adapter.md`](game-adapter.md)
- Architecture: [`architecture.md`](architecture.md)
- Performance: [`performance.md`](performance.md)
