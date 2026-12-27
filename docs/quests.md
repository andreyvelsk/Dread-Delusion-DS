# Quests tab — the active journal in the companion

The third tab of the Dread Delusion companion mirrors the in-game **active quests** page of the
journal: a scrollable list of active quests on the left (game icon + title) and the selected
quest's title and current description on the right. Only active quests are shown, in the game's
own order, with the game's own text and art.

## Data source (probe-verified)

The in-game journal lives on `DelusionCharPanels` (`CharPanels_HasAnim`): pressing **Select, LB,
LB** opens it on the quest tab (`activeCharPanel = quest`, `questSubCat = tab1`), which is the
first scroll sub-category (`IconQuest`). The live probe (`tools/quest-probe/`) verified:

- **Active quest list** — `DelusionTasks.instance.playerTasks.taskDataList` (`List<Task>`),
  filtered by `!task.isComplete`, keeping the list order. This matches the rows the game fills
  (`LongItem_1..3`, `questName`) on the active quests page.
- **Title** — `Task.taskTitle` (localized by `DelusionTextFiles`, e.g. `Охота за Велой Каллозе`).
- **Description** — `Task.activeStage.stageDescription` (current stage text). The game's TMP
  markup is preserved: `<br>` line breaks and ` <#FF251A>…</color>` keyword highlights (e.g.
  `Низовья`).
- **Icon** — `DelusionItemDatabase.instance.ReturnSprite(Task.taskSpriteID)`. The sprites come
  from `ICONS_Quest` (512×512) and `ICONS_40pix` (400×400); e.g. `FactionInq` → the eye, `QuestHallow`
  → the floating city, `EmblemLock` → the scroll lock. Icons are read through the same
  `SpritePixelReader` + `PngEncoder` path as the other companion art and cached per context and
  sprite reference.
- **Journal/quest art** — the third tab uses the game's `IconQuest` (25×25), and the quest page
  decor is taken from the journal hierarchy: `DarkPaperPanel` (paper panel), `Side-Journal-Panel`
  (side sheet), `DarkPaperButton` (title bar), `DarkPaperHighlight` (body/active row) and
  `DarkPaperButton_Disabled` (row).

The probe (`tools/quest-probe/QuestProbePlugin.cs`, notes in `shots/quest-probe*.log`) is
isolated from the companion; it hooks `DelusionStats.SlowUpdate`, dumps the task list, icons and
active quest UI texts/images, and exports the relevant sprites next to `LogOutput.log`.

## Backend

- [`QuestSnapshot`](../src/domain/QuestSnapshot.cs) — `Available`, `Reason`, ordered `QuestItem`s
  (`Id`, `Title`, `Description`, `Icon` data URL).
- [`QuestSnapshotComparer`](../src/domain/QuestSnapshotComparer.cs) — structural comparison so the
  same quest list is not serialized or sent twice.
- [`QuestSnapshotProvider`](../src/game-adapter/QuestSnapshotProvider.cs) — reads
  `DelusionTasks.playerTasks.taskDataList`, filters `!isComplete`, caches icon PNGs per context;
  every game field read is guarded with `try/catch`.
- [`DreadDelusionV1Reader.ReadQuests`](../src/game-adapter/DreadDelusionV1Reader.cs) — called from
  the `DelusionStats.SlowUpdate` postfix in
  [`CompanionPlugin.OnStats`](../src/CompanionPlugin.cs).
- [`CompanionRuntime.PublishQuests`](../src/application/CompanionRuntime.cs) — sends
  `quest_state` on change and resends it after a reconnect.
- [`StateSerializer.SerializeQuestState`](../src/protocol/StateSerializer.cs) — wire format (see
  [`protocol.md`](protocol.md)).

## Page

- [`index.html`](../packages/dreaddelusion/page/index.html) — third tab button in window 3 of the
  frame (`data-tab="quests"`, `data-icon="quests"`) and the `#quests` section.
- [`quest-view.js`](../packages/dreaddelusion/page/quest-view.js) — renders the quest list and
  detail, handles selection (defaults to the first quest, keeps the selection while the quest
  remains), parses the game's TMP subset safely into text spans/line breaks, and applies the
  common game paper sprite from `journal.sprites` (`panel`) to both panels; CSS tokens are the
  fallback. The active quest is highlighted only by the red background behind its icon
  (`--quest-select: #48151a`, sampled from the game); no CSS borders/frames are added to the new
  elements, the right panel uses the common paper texture (no `Side-Journal-Panel` frame asset),
  and the description has no background/frame of its own (no `DarkPaperHighlight` asset).
- [`style.css`](../packages/dreaddelusion/page/style.css) — two-panel layout inside the frame's
  content area, scrollable list and description, `--quest-mark` for the in-game red highlight.
- [`protocol.js`](../packages/dreaddelusion/page/protocol.js) / [`state-store.js`](../packages/dreaddelusion/page/state-store.js) —
  `quest_state` parsing and state storage.

## Tests

- Backend: [`tests/QuestTests.cs`](../tests/QuestTests.cs) — active filter/order, icon caching,
  unavailable states, comparer, serializer and runtime send/reconnect semantics;
  [`tests/JournalTests.cs`](../tests/JournalTests.cs) — third tab `quests`, decor sprites and
  `journal_asset` messages; [`tests/RuntimeTests.cs`](../tests/RuntimeTests.cs) — runtime
  publish/reconnect.
- Page: [`preview/test-page.cjs`](../packages/dreaddelusion/preview/test-page.cjs) — `quest_state`
  validation, store replacement, markup parser/renderer, selection, empty/unavailable states,
  decor backgrounds.
