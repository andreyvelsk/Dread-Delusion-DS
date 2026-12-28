# Development

## Prerequisites

- **.NET SDK 10** (builds the plugin with target `net6.0`, the tests and the interop generator).
- **Python 3** (`fetch-deps.py`, `pack.py`).
- **Node.js** (for the offline page tests).
- **Internet** for the first dependency download (see below).
- **Game files** of the version the plugin targets (`GameAssembly.dll`, `global-metadata.dat`),
  only for generating the interop assemblies once per game version. They are not stored in git.

## Dependencies (`companion/.deps/`)

Build dependencies are pinned in [`deps.lock.json`](../deps.lock.json) with a URL and `sha256`:

| Entry | What | Where it lands |
|---|---|---|
| `bepinex` | BepInEx 6 IL2CPP be.794 (same archive as `install.downloads`) | `.deps/bepinex/` (`BepInEx/core`, `dotnet`, doorstop files) |
| `unity-libs` | Unity 2022.3.60 base libraries from `unity.bepinex.dev` | `.deps/unity-libs/` |
| interop | game assemblies generated from your game files | `.deps/interop/` |

`.deps/` is git-ignored and fully reproducible.

### 1. Download and verify BepInEx and unity-libs

```sh
python3 companion/tools/fetch-deps.py
```

The script downloads each archive into `.deps/cache/`, checks its `sha256` against
`deps.lock.json` (it stops on a mismatch) and unpacks it. It does nothing if the archives are
already unpacked and match the lock file. To change a version, edit `deps.lock.json` and run it
again.

### 2. Generate the interop assemblies (once per game version)

The interop assemblies (`Assembly-CSharp.dll`, `UnityEngine.*.dll`, …) are produced from the game
binaries by the generator in [`tools/interop-gen`](../tools/interop-gen/Program.cs:1). Pass the
folder of your game installation (it must contain `GameAssembly.dll` and `global-metadata.dat`):

```sh
python3 companion/tools/gen-interop.py "/path/to/Dread Delusion"
# or
DDC_GAME_DIR="/path/to/Dread Delusion" python3 companion/tools/gen-interop.py
```

The script runs `fetch-deps.py`, builds the generator and writes the assemblies to
`companion/.deps/interop/`. It uses the base libraries from step 1 (`companion/.deps/unity-libs`):
without them `UnityEngine.CoreModule` is incomplete and the plugin does not compile. Regenerate
after every game update.

### Checking the dependencies

```sh
ls companion/.deps/bepinex/BepInEx/core/BepInEx.Core.dll companion/.deps/interop/Assembly-CSharp.dll
```

## Build

```sh
python3 companion/tools/fetch-deps.py                      # step 1, once
dotnet build companion/src/DreadDelusionCompanion.csproj -c Release
```

Result: `companion/src/bin/Release/DreadDelusionCompanion.dll`. The project takes its references
from `companion/.deps/` (the `DdcDeps` property in the csproj).

Copy the DLL into the package:

```sh
cp companion/src/bin/Release/DreadDelusionCompanion.dll \
   companion/packages/dreaddelusion/game/BepInEx/plugins/DreadDelusionCompanion/
```

## Package build (`.ddcompanion`)

A `.ddcompanion` is a zip of `packages/dreaddelusion/` — `companion.json`, `page/` and `game/` —
that DroidDeck imports. `preview/` and dotfiles are excluded by the packer.

```sh
# 1. dependencies (once) and the plugin DLL into the package (see Build above)
python3 companion/tools/fetch-deps.py
dotnet build companion/src/DreadDelusionCompanion.csproj -c Release
cp companion/src/bin/Release/DreadDelusionCompanion.dll \
   companion/packages/dreaddelusion/game/BepInEx/plugins/DreadDelusionCompanion/

# 2. zip it
python3 companion/tools/pack.py
# → companion/dist/dread-delusion-ds-0.10.0.ddcompanion
```

The optional workspace script (repository parent folder) `tools/release-companion.py --package-only` does the same steps and checks the
archive (manifest `id` `dread-delusion-ds`, file name `dread-delusion-ds-<version>.ddcompanion`).

## Device tools

`tools/deploy_bepinex.sh` (workspace root) assembles BepInEx, interop and unity-libs from
`.deps/` into `companion/.deps/deploy/` and pushes them to the device with `adb`. It runs
`fetch-deps.py` itself. The `dd-diag` and UnityExplorer dev plugins are not included.

### Hot reloading the page (no game restart)

With the game running and the companion page open, `tools/hot-reload-companion.sh [package-dir]`
copies the package's `page/` into the installed package under the DroidDeck app and reloads the
WebView through its DevTools socket. Page-only changes (CSS/JS/HTML) need no game restart:

- DroidDeck keeps the bridge to the game open across a WebView reload but does not re-emit the
  current status afterward, so a plain `Page.reload` leaves the fresh `bridge.js` in `waiting`
  and the page ignores incoming messages. The script re-applies `droiddeck._status('connected')`
  after the load when the page was connected before; that triggers the page's `assets_hello`.
- A repeated `assets_hello` on the same bridge connection tells the plugin (`CompanionRuntime`)
  that the page reloaded. It clears the dynamic publish caches, so the next tick re-sends
  `dd_state`, `map_state`, `quest_state` and `inventory_state`; the static assets come from the page's IndexedDB cache.
- Plugin C# changes still require a game restart; only the package's `page/` is hot-reloaded.
- The repeated-`assets_hello` state resend is **DEBUG-only** (`#if DEBUG` in
  `CompanionRuntime`): build the plugin with `dotnet build companion/src/DreadDelusionCompanion.csproj -c Debug`
  for development hot reload. Release builds — and the `.ddcompanion` package — do not contain
  this path, and `tools/hot-reload-companion.sh` itself is outside the package (never packed).
  The repeated-hello test runs in Debug (`dotnet run --project companion/tests/AssetHandshakeTests.csproj -c Debug`).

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
| Journal | `dotnet run --project companion/tests/JournalTests.csproj -c Release` | Frame, top tab (backpack/inventory/quest) and journal sub-tab icon/decor extraction, cache, dynamic localized captions, `journal_assets`/`journal_labels`/`journal_asset` serialization |
| Inventory | `dotnet run --project companion/tests/InventoryTests.csproj -c Release` | Useables filter and game-order sort (including duplicate instance ids), fields/icons, unavailable cases, comparer, serializer, `inventory_use` parsing/validation/`UseItemFromInv`, publisher version/reconnect/hot-reload |
| Map and journal reconnect | `dotnet run --project companion/tests/RuntimeTests.csproj -c Release` | `map_assets`/`map_state` and `journal_assets`/`journal_asset` are sent once and re-sent after a reconnect; parsing of `assets_hello`, `AssetCache.Key`, `cacheKey` in the serializers |
| Asset handshake | `dotnet run --project companion/tests/AssetHandshakeTests.csproj -c Release` | On a real socket: key match/mismatch, partial `have`, grace 0 and 300 ms, reconnect, repeated hello (page reload) resending dynamic state |
| Page | `node companion/packages/dreaddelusion/preview/test-page.cjs` | Protocol parsing, store, DOM rendering, incremental update, icons, map, inventory grid/selection (`inventory_use`) |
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
  game/BepInEx/config/BepInEx.cfg   # console off + [IL2CPP] settings for interop generation
  preview/                     # sample.txt and the offline page test
```

The manifest [`companion.json`](../packages/dreaddelusion/companion.json:1) describes:

- `link` — TCP port, framing, token;
- `install.files` — what to copy into the game folder: the plugin DLL and
  `game/BepInEx/config/BepInEx.cfg` (console off + `[IL2CPP]` settings for interop generation);
- `install.downloads` — BepInEx 6 IL2CPP be.794: the official archive, `sha256`, unpacking into
  `windows_content`, `ifMissing` — do not download if BepInEx is already installed;
- `install.env` — `WINEDLLOVERRIDES=winhttp=n,b`;
- `permissions` — `commands` (the page may send commands).

## Installing on the device

BepInEx is installed automatically when the package is enabled: `install.downloads` downloads the
be.794 archive, verifies its `sha256` and unpacks it into `windows_content`. Internet is required
during installation; after installation the game works offline.

## Debugging

- **Plugin log**: `BepInEx/LogOutput.log` next to the game exe.
- **Game log**: `…/compatdata/1574240/pfx/drive_user/AppData/LocalLow/Lovely Hell Place/Dread Delusion/Player.log`.
- **Page**: `chrome://inspect` with debugging enabled; the WebView console is written to the
  DroidDeck log.
- **Offline page check**: `node companion/packages/dreaddelusion/preview/test-page.cjs`.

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
