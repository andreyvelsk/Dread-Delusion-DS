# Player stats tab — Character → Броня

The third top tab (the skull, matching the game's Character tab) mirrors the in-game Journal →
Character → second sub-tab (`Броня`). It has no sub-tabs and is read-only: selecting a stat only
changes the right-hand detail panel.

## Content and layout

- **Left panel** — three top cards (`armour`, `weapon1`, `weapon2`) above eight skill stats in a
  two-column × four-row grid (`attack`, `defence`, `lockpick`, `agility`, `lore`, `casting`,
  `charm`, `barter`), in the game's visual row-major order. Each cell shows **only its game icon
  and integer value**; the value is coloured with the game's colour rule.
- **Right panel** — mirrors the Inventory → Useables detail panel: the selected stat's localized
  name as title, its icon and its localized description (raw text parsed safely for the game's
  TMP markup). The default selection is the first card (`armour`); tapping any cell selects it
  locally (no game command is sent).
- Panel backgrounds use the journal `panel` sprite (`DarkPaperPanel`); cell borders use the
  journal `highlight` sprite (`DarkPaperHighlight`, transparent interior); value numbers sit
  directly on the cells in larger type with no box sprite behind them; the active cell overlays
  the same red highlight gradient as the active inventory card. All sprites travel in the cached
  journal asset group.

## Data source (probe-verified)

Runtime probe: [tools/player-probe](../../tools/player-probe/REPORT.md) (`dd-player-probe`,
isolated from the companion). Key findings:

- **Slots** — 11 `CharStatSlot` components under
  `DelusionCharPanels.instance.characterPanel` with `charSlotType == Skill`, identified by
  `typeIfSkill` (`Armour`, `Weapon1`, `Weapon2`, `Attack`, `Defence`, `Lockpick`, `Agility`,
  `Lore`, `Cast`, `Charm`, `Barter`).
- **Pre-open state** — before the Character stats page is opened, contexts are null, labels are
  placeholders and weapon icons are stale prefab placeholders. Calling `CharStatSlot.RefreshValues()`
  on all 11 slots populates localized `contextTitle`/`contextString`, icons, values and colours at
  once. The provider calls it once per game context and caches those strings/icons/colour fields.
- **Values** — armour and the eight skills use `CharacterStats` `Stat.GetValue()` (`armour`,
  `damage`, `defence`, `lockpick`, `agility`, `lore`, `casting`, `charm`, `barter`). Weapon cards
  use the equipped item's `ItemInstance.ReturnStatValue()` from
  `DelusionEquipment.instance.eqpWeapons[0/1]` (the `CharacterStats.weapon1Damage`/`weapon2Damage`
  fields are 0 in this build and are not displayed).
- **Colours** — for armour and skills compare `Stat.GetValue()` with `Stat.GetValueNoBuffs()`:
  `>` good `#FFEB04`, `<` bad `#FF0000`, equal normal `#FFFFFF` (read from the slot's
  `goodColour`/`badColour`/`normalColour`). Weapon cards are always white.
- **Icons** — armour `EmblemArmour`; weapon 1/2 are the equipped items' `ReturnItemSprite()`
  (falling back to `IconWeapons` when empty); the eight stat icons are the static `IconDamage`,
  `IconStatus`, `IconPick`, `IconAgility`, `IconLore`, `IconCasting`, `IconCharm`, `IconBuy`.
  Icons are encoded via `QuickSlotSpriteProvider` (shared LRU cache).

## Protocol

`player_state` — see [`protocol.md`](protocol.md#player_state--player--character-stats-game--page-on-change-and-after-a-reconnect).
Sent only when the snapshot changes and re-sent after a reconnect; `cards` has 3 items and `stats`
8, each with `id`, `name`, `description`, `value`, `color` (`#RRGGBB`) and `icon` (PNG data URL or
`null`). No commands are defined for this tab.

## Tests

- Backend: [`tests/PlayerTests.cs`](../tests/PlayerTests.cs) — provider values/order, localized
  names/descriptions, icon extraction/cache and dynamic weapon icons, colour rules, empty weapon
  fallback, `RefreshValues` once per context/clear/retry, unavailable cases, comparer, serializer,
  journal 4-tab extraction and runtime publish/version/reconnect/hot-reload semantics.
- Page: [`preview/test-page.cjs`](../packages/dreaddelusion/preview/test-page.cjs) —
  `player_state` parsing/validation, store replacement, 3+8 rendering, icon-only cells with game
  colours, local selection and detail updates, markup parsing, unavailable state, 4-tab layout and
  CSS assertions.
