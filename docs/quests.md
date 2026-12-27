# Quests journal — active and completed quests in the companion

The journal main tab (the goblet in the game's top tab row) mirrors the in-game **Quests**
journal. Under the top tabs it carries the game's sub-tab row — **Active quests**,
**Completed quests** and **Map** — and each quest page shows a scrollable list on the left (game
icon + title) and the selected quest's title and description on the right, in the game's own
order, text and art.

## Navigation (mirrors the game)

In the game, **Select** opens the journal on the **Map** sub-tab (third), and **LB, LB** moves to
the **Active quests** sub-tab (first). The companion uses the same navigation:

- top tabs: **Inventory** (backpack — first and default), **Resources** (sword — Equipment) and
  **Journal** (goblet — Quests); the old top-level Map / Quests tab buttons are gone;
- the Journal main tab shows the sub-tab row under the top tabs, with the **Map** sub-tab active
  by default (as when the journal opens in game);
- tapping **Active quests**, **Completed quests** or **Map** switches the panel; the row is hidden
  on the Resources tab.

The sub-tab row uses the game's sprites and placement (frame coordinates from
`MainPanel/SubCat_Tabs_Top`): three 58.96×41.09 px tabs (selected,
`DarkPaperPanel_Highlight` without an outer frame) / 58.96×26.67 px tabs (unselected,
`DarkPaperButton_Disabled`) at left 14.69% / 29.77% / 44.86%, sharing the bottom edge at frame
y 27.68%; the icons are `IconQuest`, `IconQuestComplete` and `IconMap` (25×25). The journal
content starts below the row (frame y 26.24%) and its backing is layered above the sub-tabs, so it
covers their lower edge as in the game.

## Data source (probe-verified)

The in-game journal lives on `DelusionCharPanels` (`CharPanels_HasAnim`): pressing **Select, LB,
LB** opens it on the quest tab (`activeCharPanel = quest`, `questSubCat = tab1`), which is the
first scroll sub-category (`IconQuest`); `Select` alone opens `questSubCat = tab3` (`IconMap`).
The live probe (`tools/quest-probe/`) verified:

- **Quest lists** — `DelusionTasks.instance.playerTasks.taskDataList` (`List<Task>`), split by
  `task.isComplete` into active and completed lists while keeping the game's list order in each.
  This matches the rows the game fills (`LongItem_1..3`, `questName`) on both sub-tabs.
- **Title** — `Task.taskTitle` (localized by `DelusionTextFiles`, e.g. `Охота за Велой Каллозе`).
- **Description** — `Task.activeStage.stageDescription` (current/final stage text). The game's TMP
  markup is preserved: `<br>` line breaks and ` <#FF251A>…</color>` keyword highlights (e.g.
  `Низовья`).
- **Icon** — `DelusionItemDatabase.instance.ReturnSprite(Task.taskSpriteID)`. The sprites come
  from `ICONS_Quest` (512×512) and `ICONS_40pix` (400×400); e.g. `FactionInq` → the eye, `QuestHallow`
  → the floating city, `EmblemLock` → the scroll lock. Icons are read through the same
  `SpritePixelReader` + `PngEncoder` path as the other companion art and cached per context and
  sprite reference.
- **Sub-tab icons** — `ReturnSprite("IconQuest")` (active quests), `ReturnSprite("IconQuestComplete")`
  (completed quests) and `ReturnSprite("IconMap")` (map), all from `ICONS_25pix` (25×25).
- **Journal/quest art** — the top tab uses the goblet (`Quests neutral`, and `Quests selected` when
  active); the sub-tab row uses `DarkPaperPanel_Highlight` (selected) and `DarkPaperButton_Disabled`
  (unselected), and the quest page decor comes from the journal hierarchy: `DarkPaperPanel` (paper
  panel),
  `Side-Journal-Panel` (side sheet), `DarkPaperButton` (title bar), `DarkPaperHighlight`
  (body/active row).

The probe (`tools/quest-probe/QuestProbePlugin.cs`, notes in `shots/quest-probe*.log`) is
isolated from the companion; it hooks `DelusionStats.SlowUpdate`, dumps the task list, icons and
active quest UI texts/images, and exports the relevant sprites next to `LogOutput.log`.

## Backend

- [`QuestSnapshot`](../src/domain/QuestSnapshot.cs) — `Available`, `Reason`, ordered `Quests`
  and `Completed` lists of `QuestItem`s (`Id`, `Title`, `Description`, `Icon` data URL).
- [`QuestSnapshotComparer`](../src/domain/QuestSnapshotComparer.cs) — structural comparison of
  availability, reason, active and completed quests so the same lists are not serialized or sent
  twice.
- [`QuestSnapshotProvider`](../src/game-adapter/QuestSnapshotProvider.cs) — reads
  `DelusionTasks.playerTasks.taskDataList`, splits by `isComplete`, caches icon PNGs per context;
  every game field read is guarded with `try/catch`.
- [`DreadDelusionV1Reader.ReadQuests`](../src/game-adapter/DreadDelusionV1Reader.cs) — called from
  the `DelusionStats.SlowUpdate` postfix in
  [`CompanionPlugin.OnStats`](../src/CompanionPlugin.cs).
- [`CompanionRuntime.PublishQuests`](../src/application/CompanionRuntime.cs) — sends
  `quest_state` on change and resends it after a reconnect.
- [`StateSerializer.SerializeQuestState`](../src/protocol/StateSerializer.cs) — wire format (see
  [`protocol.md`](protocol.md)).
- [`JournalSpriteProvider`](../src/game-adapter/JournalSpriteProvider.cs) — extracts the frame,
  the four top tab icons (`backpack` / `inventory` / `player` / `quest`, each with its active
  `<id>-active` sprite), the three sub-tab icons (`subtab-active`, `subtab-completed`,
  `subtab-map`) and the six decor sprites (`panel`, `side-panel`, `title-bar`, `highlight`,
  `row`, `subtab-highlight`), cached per game context.

## Page

- [`index.html`](../packages/dreaddelusion/page/index.html) — four top tab buttons
  (`data-tab="inventory"`, `data-tab="resources"`, `data-tab="player"`, `data-tab="journal"`), the `#journal-subtabs`
  row with the three sub-tab buttons (`data-subtab="active-quests" | "completed-quests" | "map"`)
  and the `#inventory` / `#player` / `#map` / `#quests` sections.
- [`journal-view.js`](../packages/dreaddelusion/page/journal-view.js) — paints the frame, top tab
  icons, sub-tab icons/backgrounds and switches the main tab and sub-tabs; the Map sub-tab is the
  default (opening the journal mirrors Select); switching subtabs re-renders the map or tells the
  quest view which list to show. The Inventory tab is the default main tab.
- [`quest-view.js`](../packages/dreaddelusion/page/quest-view.js) — renders the active or
  completed list and detail, handles selection (defaults to the first quest per sub-tab, keeps
  each sub-tab's selection while the quest remains), parses the game's TMP subset safely into
  text spans/line breaks, and applies the common game paper sprite from `journal.sprites`
  (`panel`) to both panels; CSS tokens are the fallback. Selecting a quest updates only the
  selected row highlight/`aria-selected` and the detail panel in place — the rows are not
  rebuilt and the list's manual scroll position is preserved on both sub-tabs (row pointer-down
  default focus is suppressed so tapping cannot scroll a row into view). Rows are rebuilt only
  when the list data/titles/icons or sub-tab changes; same-sub-tab refreshes restore the scroll
  position, and a sub-tab switch starts at the top. The active quest is highlighted only by
  the red background behind its icon (`--quest-select: #48151a`, sampled from the game); no CSS
  borders/frames are added to the new elements, the right panel uses the common paper texture (no
  `Side-Journal-Panel` frame asset), and the description has no background/frame of its own (no
  `DarkPaperHighlight` asset).
- [`style.css`](../packages/dreaddelusion/page/style.css) — frame-percentage positions for the
  top tabs and the sub-tab row, the shifted journal content opening (content starts below the
  sub-tab row for the Journal main tab), two-panel quest layout, scrollable list and description,
  `--quest-mark` for the in-game red highlight.
- [`protocol.js`](../packages/dreaddelusion/page/protocol.js) / [`state-store.js`](../packages/dreaddelusion/page/state-store.js) —
  `journal_assets.subtabs`, `journal_asset` sprites, `quest_state` `quests`/`completed` parsing
  and state storage. Both new fields are optional for older plugins.

## Tests

- Backend: [`tests/QuestTests.cs`](../tests/QuestTests.cs) — active/completed split and order,
  icon caching, unavailable states, comparer, serializer and runtime send/reconnect semantics;
  [`tests/JournalTests.cs`](../tests/JournalTests.cs) — four top tabs (backpack/inventory/player/quest),
  three sub-tab icons, six decor sprites and `journal_asset` messages; [`tests/RuntimeTests.cs`](../tests/RuntimeTests.cs) —
  runtime publish/reconnect.
- Page: [`preview/test-page.cjs`](../packages/dreaddelusion/preview/test-page.cjs) — `quest_state`
  validation (including `completed`), store replacement, markup parser/renderer, active/completed
  selection, empty/unavailable states, journal sub-tab layout/rendering/switching and decor
  backgrounds, plus selection scroll preservation (no list rebuild/scroll jump on row taps for
  active and completed lists, and scroll kept across same-list refreshes).
