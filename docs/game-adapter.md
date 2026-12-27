# Game adapter

The adapter connects the companion to the internal types of Dread Delusion. It reads the state and
executes commands **only on the Unity main thread**, through Harmony patches.

## Harmony hooks

Installed in [`CompanionPlugin.Load`](../src/CompanionPlugin.cs:23):

| Patch | Game method | Purpose |
|---|---|---|
| `dreaddelusion.companion` | `DelusionStats.SlowUpdate` (postfix) | Read the state and publish the snapshot |
| `dreaddelusion.companion.commands` | `DelusionPlayerActions.Update` (postfix) | Process one command per frame |

`SlowUpdate` is called by the game periodically (not every frame), so state reading is not tied to
the frame rate. The state is read on **every** `SlowUpdate` call — this is cheap because icons are
cached and identical snapshots are not serialized. The in-game GUI bars are updated from the same
`SlowUpdate` but look smooth thanks to per-frame interpolation; the companion page mirrors this
smoothing so the bars move smoothly too. `Update` is called every frame — commands are processed
one at a time so as not to block the frame.

## State reading

[`DreadDelusionV1Reader.Read`](../src/game-adapter/DreadDelusionV1Reader.cs:34):

1. Checks that `characterStats` and the region are available. If the region is not loaded
   (`currentMasterRegion == 0`) — returns `ResourceSnapshot.Unavailable` and clears the icon cache.
2. On a change of the `DelusionStats` instance (a new game context) resets the icon cache.
3. Reads resources: `currentHealth`/`maxHealth`, `currentMana`/`maxMana`,
   `currentStamina`/`maxStamina`. A value is dropped if the maximum is ≤ 0 or the current value is
   not finite. Resources are still sent in the snapshot, but the page **ignores** them (the first
   tab shows only item cards).
4. Reads the quick slots from `DelusionEquipment.instance.eqpUseables` (an array of 6 elements).
5. Reads the spell slots from `DelusionEquipment.instance.eqpSpells` (an array of 6 elements), the
   active index from `CharacterStats.spellQuickSlot` and the number of unlocked slots from the
   `CharacterStats.casting` skill.

### Quick slots

[`ReadSlots`](../src/game-adapter/DreadDelusionV1Reader.cs:53) collects, for each non-empty slot:

- `itemInstanceID` — the instance identifier;
- `item.itemID` — the game identifier;
- `ReturnItemName()` — the display name;
- `rarity` — the rarity;
- `amount` — the amount;
- `isStackable` — whether the item stacks (`Item.isStackable`; potions and throwing knives do,
  the compass and map do not);
- the icon via [`QuickSlotSpriteProvider`](../src/game-adapter/QuickSlotSpriteProvider.cs:14).

The active index comes from `CharacterStats.itemQuickSlot`. If the slot array is unavailable or has
the wrong length, `QuickSlotSnapshot.Unavailable` is returned with a reason.

### Spell slots

[`ReadSpells`](../src/game-adapter/DreadDelusionV1Reader.cs:137) reads the second card group —
spells — following the quick-slot pattern:

- **Array** — `DelusionEquipment.instance.eqpSpells` (6 positions). For each non-empty slot the
  same fields as for items are collected (`itemInstanceID`, `item.itemID`, `ReturnItemName()`,
  `rarity`, `amount`, `isStackable`), and the icon is taken via
  [`QuickSlotSpriteProvider`](../src/game-adapter/QuickSlotSpriteProvider.cs:14) — the same
  `ItemInstance.ReturnItemSprite()` as for items (atlas `ITEMS_Spells`, `textureRect` 62×62).
- **Active index** — `CharacterStats.spellQuickSlot` (enum `QuickSlot`).
- **"Casting" skill** — `CharacterStats.casting` (`SkillType.Casting`); the value is taken
  **with buffs** (`GetValue()`), as in the game.
- **Number of unlocked slots** — by the thresholds of the in-game
  `DelusionEquipment.CalculateSpellSlots()` (`20/30/40/50/60` → `+1` slot, slot 0 is always
  open):

  | Casting | 0–19 | 20–29 | 30–39 | 40–49 | 50–59 | 60+ |
  |---|---|---|---|---|---|---|
  | Unlocked slots | 1 | 2 | 3 | 4 | 5 | 6 |

  The page draws the first `availableCount` slots as available and the rest as locked.

If the array is unavailable, has the wrong length, or the read fails, `SpellSlotSnapshot.Unavailable`
is returned with a reason (every game field read is wrapped in `try/catch`).

## Icon extraction

[`QuickSlotSpriteProvider`](../src/game-adapter/QuickSlotSpriteProvider.cs:14):

1. Takes the item sprite (`ReturnItemSprite`). Rejects packed atlases with rotation.
2. Checks the `textureRect`: positive sizes, inside the texture, no more than 128×128 pixels.
3. Builds the cache key: `Sprite.GetInstanceID()`, `Texture.GetInstanceID()`, `Texture.updateCount`,
   the rectangle coordinates and sizes.
4. On a cache hit returns the ready data URL.
5. Otherwise copies the texture into a `RenderTexture`, reads the pixels, flips vertically, encodes
   to PNG ([`PngEncoder`](../src/game-adapter/PngEncoder.cs:8)) and stores it in the cache.

### Icon cache

- **Key** accounts for the actual identity of the sprite and texture, as well as `updateCount` —
  when the texture changes the entry is invalidated.
- **Limit** — 64 entries, LRU eviction.
- **Errors are not cached**: a temporary failure returns `null` but is not remembered, so the next
  attempt tries to read the sprite again.
- **Clearing** (`Clear`) is called when the region is unavailable, the game context changes, a
  state read fails, or the plugin unloads.

### Card sprites

[`CardSpriteProvider.TryRead`](../src/game-adapter/CardSpriteProvider.cs:42) reads the static UI
sprites once per game context and caches them:

- from the first `invSlot_*` cell of the inventory page (`inventoryPanel`, falling back to
  `mainPanel`) — the inventory-card border (`slot` = `DarkPaperHighlight`, 70×70 Sliced, transparent
  interior with a thin border so the paper panel shows through, matching the in-game journal cards);
- from the first `itemSlot_*` cell of the equipment page (`equipmentPanel`) — the active-slot
  highlight (`slot-active` = `testButton_Selected`, still sent for compatibility but no longer
  rendered by the page, whose active cards keep the `slot` border and overlay a `--quest-select` /
  `--quest-select-hi` red gradient highlight) and the empty item-slot placeholder
  (`placeholder` = `IconUsable`);
- from the spell grid (`Tab2_Spells` on the same page) — the empty available spell-slot
  placeholder (`spell-placeholder` = `IconSpells`) and the locked spell-slot cross
  (`spell-locked` = `EmblemCross`).

The spell sprites are read from the child `icon*` object of the `SpellSlot_*` / `DummySpell_*`
cells. If a sprite is unavailable (older game version), the page falls back to `placeholder` and a
JS-drawn cross.

## Inventory (Useables)

[`InventorySnapshotProvider`](../src/game-adapter/InventorySnapshotProvider.cs) reads the usable
items from `DelusionInventory.instance.inventoryData.inventoryDataList` (`List<ItemInstance>`):

- filters `item.item.itemCategory == ItemCategory.USEABLE`;
- preserves the game's display order by copying the filtered items into a `List<ItemInstance>` and
  sorting it with the same unstable `List.Sort` comparator on rarity descending
  (`((int)b.rarity).CompareTo((int)a.rarity)`); equal-rarity items therefore keep the same
  permutation as in the in-game Inventory → Useables page;
- maps each item to `InventoryItem` with `itemInstanceID`, `item.itemID`,
  `ReturnItemName()`, raw `ReturnItemDescription()` (line breaks and `[[…]]` highlights),
  `rarity.ToString()`, `amount`, `item.isStackable` and the icon from
  `QuickSlotSpriteProvider.TryGetDataUrl(item)` (the same sprite cache/limits as slots);
- every game read is guarded with `try/catch`; a missing `DelusionInventory` / `inventoryData` /
  list, an unloaded region or a read exception degrades to `InventorySnapshot.Unavailable`.

`DreadDelusionV1Reader.ReadInventory` delegates to the provider; `CompanionPlugin.OnStats`
publishes the snapshot through `CompanionRuntime.PublishInventory` (versioned, sent on change and
after a reconnect). Instance ids are not unique (stacks of the same item share `instanceId` and
`itemId`), so selection is by list index.

## Quests

[`QuestSnapshotProvider.Read`](../src/game-adapter/QuestSnapshotProvider.cs:17) (called through
[`DreadDelusionV1Reader.ReadQuests`](../src/game-adapter/DreadDelusionV1Reader.cs) from the same
`SlowUpdate` hook) reads the active and completed quests from the game's journal:

- `DelusionTasks.instance.playerTasks.taskDataList` (`List<Task>`), split by `task.isComplete`
  into the active and completed lists, preserving the game's list order in each;
- `task.taskID`, `task.taskTitle` and `task.activeStage?.stageDescription` (raw text with TMP
  markup, e.g. `<#FF251A>…</color>` and `<br>`);
- the icon via `DelusionItemDatabase.instance.ReturnSprite(task.taskSpriteID)` (sprites from
  `ICONS_Quest` / `ICONS_40pix`), encoded with `SpritePixelReader` + `PngEncoder`, cached per game
  context and sprite reference (missing sprites are retried until the game database is ready);
- a missing task list gives `QuestSnapshot.Unavailable("quest data unavailable")`; an empty active
  list is still an available snapshot with zero quests.

The static journal art — the tab sprites (neutral `* neutral` and active `* selected` for the top
buttons), the sub-tab icons `IconQuest` (`subtab-active`), `IconQuestComplete`
(`subtab-completed`), `IconMap` (`subtab-map`) and the decor sprites `panel` (`DarkPaperPanel`),
`side-panel` (`Side-Journal-Panel`), `title-bar` (`DarkPaperButton`), `highlight`
(`DarkPaperHighlight`), `row` (`DarkPaperButton_Disabled`), `subtab-highlight` (`DarkPaperPanel_Highlight`) — is extracted once with the journal frame by
[`JournalSpriteProvider`](../src/game-adapter/JournalSpriteProvider.cs).

## Player stats (Character → Броня)

[`PlayerSnapshotProvider.Read`](../src/game-adapter/PlayerSnapshotProvider.cs:66) (called through
[`DreadDelusionV1Reader.ReadPlayer`](../src/game-adapter/DreadDelusionV1Reader.cs:373) from the
same `SlowUpdate` hook) reads the Character stats page:

- finds the 11 `CharStatSlot` components with `charSlotType == Skill` under
  `DelusionCharPanels.instance.characterPanel` (`typeIfSkill`: Armour, Weapon1, Weapon2, Attack,
  Defence, Lockpick, Agility, Lore, Cast, Charm, Barter), using reflection for the protected
  `image`, `nullSprite`, `contextTitle`, `contextString`, `goodColour`, `badColour` and
  `normalColour` fields;
- before the page has ever been opened the contexts are null, labels are placeholders and
  weapon icons are stale prefab placeholders, so the provider calls `CharStatSlot.RefreshValues()`
  once for the 11 slots per game context (retrying while contexts are missing) and caches the
  localized names/descriptions, static icons and colour constants;
- armour and the eight skill rows read `CharacterStats` `Stat.GetValue()` (armour, damage, defence,
  lockpick, agility, lore, casting, charm, barter); the colour compares `GetValue()` with
  `GetValueNoBuffs()` (`>` good `#FFEB04`, `<` bad `#FF0000`, equal normal `#FFFFFF`), read from
  the slot's colour fields;
- the two weapon cards use `DelusionEquipment.instance.eqpWeapons[0/1]`:
  `ItemInstance.ReturnStatValue()` for the value and `ReturnItemSprite()` for the icon (fallback
  `IconWeapons` from the slot's `nullSprite` when empty), always white. They are **not**
  `CharacterStats.weapon1Damage`/`weapon2Damage` (which stay 0);
- icons are encoded through the shared [`QuickSlotSpriteProvider`](../src/game-adapter/QuickSlotSpriteProvider.cs)
  LRU cache (the provider now accepts arbitrary `Sprite`s), so reading on every tick does not
  re-extract textures; identical snapshots are not serialized or sent.

`CompanionRuntime.PublishPlayer` sends `player_state` on change, versions it and resends it after
a reconnect (and after a DEBUG page hot reload). The page renders the left list (icons + values)
and the right detail panel (name, icon, description) like the Inventory tab; selecting a stat is
local-only and sends no command.

## Map

[`DreadDelusionV1Reader.ReadMap`](../src/game-adapter/DreadDelusionV1Reader.cs:108) is read from the
same `SlowUpdate` hook as the resources:

1. Takes `DelusionBooks.instance.mapUI`; if `null` — returns `null`.
2. Reads the cached assets (sprites + layout) and the region open state via
   [`MapSpriteProvider`](../src/game-adapter/MapSpriteProvider.cs:17).
3. Reads the cached landmarks and their open state via
   [`MapLandmarkProvider`](../src/game-adapter/MapLandmarkProvider.cs:26).
4. Finds `GetPlayerMapPos` and reads `southPercentage`/`westPercentage`.
5. Reads `hasCompass`.

The region sprites and layout are static for a game context, so they are extracted **once** and
cached by `contextId`; on every tick only the `activeSelf` of the regions and the player position
are read. Unlike item icons, there is no 128×128 limit — large sprites are downscaled to fit the
transport line limit. More details: [`map.md`](map.md).

> The map sprite cache is **not** cleared when the region is not yet loaded: otherwise the sprites
> would be re-extracted on every tick until the save loads. This path clears only the slot icon
> cache ([`ClearQuickSlots`](../src/game-adapter/DreadDelusionV1Reader.cs:28)).

### Location landmarks

[`MapLandmarkProvider`](../src/game-adapter/MapLandmarkProvider.cs:26) extracts the location
landmarks (sprite, rectangle and localized name) and caches them by `contextId`:

- **Source** — the children of `MapUserInterface.landmarkParent` (`LandmarksParent`, 47 items).
  The `landmarks` array is a subset with a duplicate, so the container is used; duplicates by `Id`
  are dropped.
- **ID** — `MapLandmark.mouseOverTooltip.titleKey` (a stable key, e.g. `LMRK_BELLTOWER`).
- **Name** — `DelusionTextFiles.instance.GetText(titleKey)` (works before the map is opened and
  for inactive landmarks); the fallback is a static `titleKey → name` table of 47 entries, then
  the `titleKey` itself.
- **Layout** — the centre in the container's local space (`container.InverseTransformPoint`) and
  [`MapLayout.Compute`](../src/game-adapter/MapLayout.cs:18), as for regions; the sprite is a
  sub-rectangle `textureRect` of a 150×150 texture.
- **Open state** — the `activeSelf` of the landmark `GameObject`; read on every tick
  ([`ReadOpen`](../src/game-adapter/MapLandmarkProvider.cs:104)).
- **Size limit** — the sprite is encoded via
  [`MapSpriteProvider.EncodeBounded`](../src/game-adapter/MapSpriteProvider.cs:144) with the same
  900 000 Base64 character limit (downscale when exceeded).
- **Reset** — [`ClearContext`](../src/game-adapter/DreadDelusionV1Reader.cs:20) resets the
  landmark cache together with the region cache.

## Command execution

[`DreadDelusionV1Reader.Use`](../src/game-adapter/DreadDelusionV1Reader.cs:33) performs a strict
sequence of checks before invoking the game action:

1. **World state**: `characterStats`, `DelusionPlayerActions`, `DelusionRegions` are available;
   the region is loaded; the player is active (`CheckIfPlayerActive`); `Time.timeScale != 0`; the
   command has not expired.
2. **Slot state**: the array has 6 elements; the snapshot is available;
   `state.Version == command.StateVersion`.
3. **Item**: the slot at `command.Index` holds an item with matching `itemInstanceID` and `itemID`.
4. **Active slot**: if `itemQuickSlot != command.Index`, the slot is switched via
   `DelusionEquipment.SwitchItem` (at most 6 times), then the check is repeated.
5. **Action**: for `quick_select` that is all — the slot has become the game's current quick slot
   (the first tap on a card). For `quick_use`, `DelusionPlayerActions.QuickUseItem` is additionally
   called (the second tap on the active card).

If any check fails, the command is rejected (`ok: false`) without side effects. This protects
against using the wrong item with a stale state.

**`spell_select`** is handled by a separate branch
([`SelectSpell`](../src/game-adapter/DreadDelusionV1Reader.cs:69)) with the same protection: the
world state, the availability of the spell snapshot and the match of `spellSlots.version` with
`stateVersion` are checked, the expected spell is present in slot `index`, then the slot is
switched via `DelusionEquipment.SwitchSpell` (at most 6 times) until it matches
`CharacterStats.spellQuickSlot`. There is no cast — the command only makes the slot current
(one-step interaction, MVP).

**`inventory_use`** (`UseInventory` in the same reader) re-checks the world state, requires an
available `inventory_state` snapshot with `version == stateVersion`, validates the item at
`index` in both the snapshot and the live sorted Useables list (identity by index + item id;
instance ids may repeat), then calls `DelusionPlayerActions.UseItemFromInv(liveItem)` directly
— the same call the game's confirmation dialog performs (`ConfirmPanel_UseItem.OnAccept` →
`ConfirmJournalItem` → `UseItemFromInv`) — and returns its boolean result. No confirmation panel
or journal state is touched.

## Replay and staleness protection

- **TTL**: the command carries `expiresAtMs`; expired ones are dropped on receipt and on execution.
- **Deduplication**: `CommandDeduplicator` does not accept a repeated `requestId` within 10 seconds.
- **State version**: `stateVersion` ties the command to the snapshot it is based on.
- **Queue**: at most 32 commands; processed one per frame.

## Adapter limitations

- The adapter is tied to Dread Delusion types (`DelusionStats`, `DelusionEquipment`,
  `DelusionPlayerActions`, `DelusionRegions`). Another game needs its own adapter.
- `QuickUseItem` uses the **current** active slot; selecting a specific item is done by switching
  the slot, not by direct addressing. That is why card interaction is two-step: `quick_select`
  makes the slot current, `quick_use` uses the item in it.
- Icons larger than 128×128 are not sent.
- Spell slots are read from `DelusionEquipment.eqpSpells`; the number of unlocked slots depends on
  the "Casting" skill (`CharacterStats.casting`), not on the array contents.
- Map sprites larger than the transport line limit are downscaled (box filter).
- Location landmarks are extracted from the children of `landmarkParent`; the ID is `titleKey`,
  the name is `DelusionTextFiles.GetText` with a fallback table of 47 entries.
- The semantics of game actions (animation, effect, consumption) are not verified by the adapter —
  it only invokes the game method and reports the result of the call.
