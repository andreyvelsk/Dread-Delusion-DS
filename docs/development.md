# Development

## Prerequisites

- **.NET SDK** (for building the plugin and tests; the plugin's target framework is `net6.0`).
- **Node.js** (for the offline page test).
- **Python 3** and **adb** (for `droiddeckctl` and device control).
- References to the game assemblies in `staging/` (BepInEx, interop assemblies) — provided by the
  parent workspace, see [`src/DreadDelusionCompanion.csproj`](../src/DreadDelusionCompanion.csproj:7).

## Build

```sh
dotnet build companion/src/DreadDelusionCompanion.csproj -c Release
```

Result: `companion/src/bin/Release/DreadDelusionCompanion.dll`.

Copy the DLL into the package before installing:

```sh
cp companion/src/bin/Release/DreadDelusionCompanion.dll \
   companion/packages/dreaddelusion/game/BepInEx/plugins/DreadDelusionCompanion/
```

## Package build (`.ddcompanion`)

A `.ddcompanion` is a zip of `packages/dreaddelusion/` — `companion.json`, `page/` and `game/` —
that DroidDeck imports. `preview/` and dotfiles are excluded by the packer.

```sh
# 1. plugin DLL into the package (see Build above)
cp companion/src/bin/Release/DreadDelusionCompanion.dll \
   companion/packages/dreaddelusion/game/BepInEx/plugins/DreadDelusionCompanion/

# 2. zip it
python3 companion/tools/pack.py
# → companion/dist/dreaddelusion-0.6.0.ddcompanion
```

The file name is `<id>-<version>` from [`companion.json`](../packages/dreaddelusion/companion.json:1),
so bump `version` before packing a release. The positional argument selects another package folder,
`--out` another output directory:

```sh
python3 companion/tools/pack.py companion/packages/dreaddelusion --out companion/dist
```

The archive is the deliverable: players import it in DroidDeck, and a catalog entry in
[DroidDeck-Companions](https://github.com/Droid-Deck/DroidDeck-Companions/blob/main/CONTRIBUTING.md)
points at it with `url`, `sha256` and `size`. `companion/dist/` is git-ignored.

## Tests

| Test | Command | What it checks |
|---|---|---|
| Transport and protocol | `dotnet run --project companion/tests/TransportTests.csproj -c Release` | Token, UTF-8, snapshot, reconnect, fragmented input, non-blocking publishing, command parsing, deduplication, structural comparison |
| Icon cache | `dotnet run --project companion/tests/SpriteCacheTests.csproj -c Release` | Sprite identity, texture/rectangle changes, retry after an error, clearing, cache limit |
| Map | `dotnet run --project companion/tests/MapTests.csproj -c Release` | Layout, resampler, size limit, comparison, serialization, provider |
| Map cache | `dotnet run --project companion/tests/ReaderTests.csproj -c Release` | The map sprite cache survives an unloaded region; a context change resets it; `includeAssets:false` does not extract sprites but reads the dynamics |
| Journal | `dotnet run --project companion/tests/JournalTests.csproj -c Release` | Frame and tab icon extraction, cache, `journal_assets`/`journal_asset` serialization |
| Map and journal reconnect | `dotnet run --project companion/tests/RuntimeTests.csproj -c Release` | `map_assets`/`map_state` and `journal_assets`/`journal_asset` are sent once and re-sent after a reconnect; parsing of `assets_hello`, `AssetCache.Key`, `cacheKey` in the serializers |
| Asset handshake | `dotnet run --project companion/tests/AssetHandshakeTests.csproj -c Release` | On a real socket: key match/mismatch, partial `have`, grace 0 and 300 ms, reconnect |
| Page | `node companion/packages/dreaddelusion/preview/test-page.cjs` | Protocol parsing, store, DOM rendering, incremental update, icons, map |
| Game font | `node companion/packages/dreaddelusion/preview/test-font.cjs` | Reading the UI font from the game files, applying it via FontFace, IndexedDB cache and fallbacks |
| Asset cache (page) | `node companion/packages/dreaddelusion/preview/test-asset-cache.cjs` | 10 cache scenarios: single record, no growth on a key change, garbage collection, quota, 20 MiB limit, no IndexedDB |
| Hydration and handshake (page) | `node companion/packages/dreaddelusion/preview/test-asset-hydrate.cjs` | hydrate/store/cacheKey/bridge/app-init: exactly one `assets_hello` per connection, debounce, `pagehide` |

The test projects share sources via `Compile Include` and isolate artifacts via
[`tests/Directory.Build.props`](../tests/Directory.Build.props:1).

## Package structure

```
packages/dreaddelusion/
  companion.json               # manifest: id, version, link, install, permissions
  page/                        # page (index.html, *.js, style.css)
  game/BepInEx/plugins/DreadDelusionCompanion/DreadDelusionCompanion.dll
  game/BepInEx/config/BepInEx.cfg   # console off + [IL2CPP] overrides for the device
  preview/                     # sample.txt and the offline page test
```

The manifest [`companion.json`](../packages/dreaddelusion/companion.json:1) describes:

- `link` — TCP port, framing, token;
- `install.files` — what to copy into the game folder: the plugin DLL and
  `game/BepInEx/config/BepInEx.cfg` (console off + `[IL2CPP]` overrides);
- `install.downloads` — BepInEx 6 IL2CPP be.794: the official archive, `sha256`, unpacking into
  `windows_content`, `ifMissing` — do not download if BepInEx is already installed;
- `install.env` — `WINEDLLOVERRIDES=winhttp=n,b`;
- `permissions` — `commands` (the page may send commands).

## Installing on the device

```sh
tools/game-control/lease.sh acquire "companion install"
tools/game-control/ddctl.sh companion push companion/packages/dreaddelusion --app 1574240
tools/game-control/lease.sh release
```

BepInEx is installed automatically when the package is enabled: `install.downloads` downloads the
be.794 archive, verifies its `sha256` and unpacks it into `windows_content`. A separate
`tools/deploy_bepinex.sh` is not needed for this package. Internet is required during
installation; after installation the game works offline.

Checking the installed DLL:

```sh
tools/game-control/ddctl.sh guest -- sh -c 'ls -l "…/BepInEx/plugins/DreadDelusionCompanion/"'
```

## Device control

Tools in [`tools/game-control/`](../../tools/game-control/README.md:1):

| Script | Purpose |
|---|---|
| `lease.sh` | `acquire` / `status` / `release` / `clear-stale` |
| `ddctl.sh` | wrapper over `droiddeckctl` (picks up the lease) |
| `launch.sh` | launch the game and wait for focus |
| `run-save.sh` | skip the intro and load Save1 |

Useful commands:

```sh
tools/game-control/ddctl.sh state                 # phase, focus, log directory
tools/game-control/ddctl.sh pacing                # frame pacing
tools/game-control/ddctl.sh screenshot shots/x.png --display bottom
tools/game-control/ddctl.sh input pad a           # input into the game
tools/game-control/ddctl.sh quit 1574240          # close the game
```

## Debugging

- **Plugin log**: `BepInEx/LogOutput.log` next to the game exe. Read it via
  `ddctl.sh guest -- sh -c 'tail -n 40 "…/BepInEx/LogOutput.log"'`.
- **Game log**: `…/compatdata/1574240/pfx/drive_user/AppData/LocalLow/Lovely Hell Place/Dread Delusion/Player.log`.
- **Page**: `chrome://inspect` with debugging enabled; the WebView console is written to the
  DroidDeck log.
- **Offline page check**: `node companion/packages/dreaddelusion/preview/test-page.cjs`.

> **Do not leave `dd-diag` enabled** during normal play — it causes stutters. See
> [`performance.md`](performance.md).

## Extending

### Add a field to the snapshot

1. Add the field to the model ([`ResourceSnapshot`](../src/domain/ResourceSnapshot.cs:1) or
   [`QuickSlotSnapshot`](../src/domain/QuickSlotSnapshot.cs:1)).
2. Fill it in [`DreadDelusionV1Reader.Read`](../src/game-adapter/DreadDelusionV1Reader.cs:34).
3. Add serialization in [`StateSerializer`](../src/protocol/StateSerializer.cs:9).
4. Account for the field in [`ResourceSnapshotComparer`](../src/domain/ResourceSnapshotComparer.cs:3)
   if it should affect publishing.
5. Add parsing and validation in [`protocol.js`](../packages/dreaddelusion/page/protocol.js:3) and
   rendering in [`resource-view.js`](../packages/dreaddelusion/page/resource-view.js:11).
6. Update the tests and [`preview/sample.txt`](../packages/dreaddelusion/preview/sample.txt:1).

### Add a command

1. Extend [`UseCommand`](../src/protocol/UseCommand.cs:5) and its `TryParse`.
2. Implement execution in [`DreadDelusionV1Reader`](../src/game-adapter/DreadDelusionV1Reader.cs:1).
3. Send the command from the page in [`app.js`](../packages/dreaddelusion/page/app.js:3).
4. Add parsing and deduplication tests.

### Updating assets/cache

Static assets (map, journal, cards) are cached on the page in IndexedDB under the game key
`AssetCache.Generation + ":" + PluginVersion` (see [`AssetCache`](../src/protocol/AssetCache.cs:12)).

- **Bump `AssetCache.Generation`** (`dd-assets-1`) when the extraction logic or the asset set
  changes: the old page cache becomes invalid and the assets are re-sent.
- **The plugin version is part of the key**
  ([`CompanionPlugin.PluginVersion`](../src/CompanionPlugin.cs:23)), so updating the companion
  invalidates the cache by itself — a separate `Generation` bump is not needed for that.
- **Rule:** the cache holds **exactly one** `current` record and is only overwritten. You must not
  introduce records per version/key/group or "snapshots" — that would break the "store does not
  grow" invariant.

To view/clear the cache manually: DevTools → **Application** → **IndexedDB** →
`dd-companion-assets` → `assets` → the `current` record (deleting it is the same as clearing the
cache).

## Conventions

- One decision — in one place; the minimal change that solves the task.
- Data is validated at the boundary (parsing incoming messages); inside — we trust it.
- Unity objects are read only on the main thread.
- Changes are accompanied by a test that calls the code the way the user does.
