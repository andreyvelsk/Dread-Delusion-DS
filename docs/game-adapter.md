# Игровой адаптер

Адаптер связывает компаньон с внутренними типами Dread Delusion. Он читает состояние и выполняет
команды **только в главном потоке Unity**, через Harmony-патчи.

## Harmony-хуки

Устанавливаются в [`CompanionPlugin.Load`](../src/CompanionPlugin.cs:23):

| Патч | Метод игры | Назначение |
|---|---|---|
| `dreaddelusion.companion` | `DelusionStats.SlowUpdate` (postfix) | Чтение состояния и публикация снимка |
| `dreaddelusion.companion.commands` | `DelusionPlayerActions.Update` (postfix) | Обработка одной команды за кадр |

`SlowUpdate` вызывается игрой периодически (не каждый кадр), поэтому чтение состояния не привязано
к частоте кадров. Состояние читается на **каждом** вызове `SlowUpdate` — это дёшево, так как иконки
кешируются, а идентичные снимки не сериализуются. Игровые GUI-полоски обновляются из того же
`SlowUpdate`, но выглядят плавными за счёт интерполяции по кадрам; страница компаньона повторяет
это сглаживание, чтобы полоски тоже двигались плавно. `Update` вызывается каждый кадр — команды
обрабатываются по одной, чтобы не блокировать кадр.

## Чтение состояния

[`DreadDelusionV1Reader.Read`](../src/game-adapter/DreadDelusionV1Reader.cs:34):

1. Проверяет, что `characterStats` и регион доступны. Если регион не загружен
   (`currentMasterRegion == 0`) — возвращает `ResourceSnapshot.Unavailable` и очищает кеш иконок.
2. При смене экземпляра `DelusionStats` (новый игровой контекст) сбрасывает кеш иконок.
3. Читает ресурсы: `currentHealth`/`maxHealth`, `currentMana`/`maxMana`,
   `currentStamina`/`maxStamina`. Значение отбрасывается, если максимум ≤ 0 или текущее не конечно.
   Ресурсы по-прежнему передаются в снимке, но страница их **игнорирует** (первая вкладка показывает
   только карточки предметов).
4. Читает быстрые ячейки из `DelusionEquipment.instance.eqpUseables` (массив из 6 элементов).
5. Читает ячейки заклинаний из `DelusionEquipment.instance.eqpSpells` (массив из 6 элементов),
   активный индекс из `CharacterStats.spellQuickSlot` и число открытых ячеек из навыка
   `CharacterStats.casting`.

### Быстрые ячейки

[`ReadSlots`](../src/game-adapter/DreadDelusionV1Reader.cs:53) для каждой непустой ячейки собирает:

- `itemInstanceID` — идентификатор экземпляра;
- `item.itemID` — игровой идентификатор;
- `ReturnItemName()` — отображаемое имя;
- `rarity` — редкость;
- `amount` — количество;
- `isStackable` — стакается ли предмет (`Item.isStackable`; зелья, метательные ножи — да, компас и
  карта — нет);
- иконку через [`QuickSlotSpriteProvider`](../src/game-adapter/QuickSlotSpriteProvider.cs:14).

Активный индекс берётся из `CharacterStats.itemQuickSlot`. Если массив ячеек недоступен или имеет
неверную длину, возвращается `QuickSlotSnapshot.Unavailable` с причиной.

### Ячейки заклинаний

[`ReadSpells`](../src/game-adapter/DreadDelusionV1Reader.cs:137) читает вторую группу карточек —
заклинания — по образцу быстрых ячеек:

- **Массив** — `DelusionEquipment.instance.eqpSpells` (6 позиций). Для каждой непустой ячейки
  собираются те же поля, что и у предметов (`itemInstanceID`, `item.itemID`, `ReturnItemName()`,
  `rarity`, `amount`, `isStackable`), а иконка берётся через
  [`QuickSlotSpriteProvider`](../src/game-adapter/QuickSlotSpriteProvider.cs:14) — тот же
  `ItemInstance.ReturnItemSprite()`, что и у предметов (атлас `ITEMS_Spells`, `textureRect` 62×62).
- **Активный индекс** — `CharacterStats.spellQuickSlot` (enum `QuickSlot`).
- **Навык «Колдовство»** — `CharacterStats.casting` (`SkillType.Casting`); значение берётся
  **с баффами** (`GetValue()`), как в игре.
- **Число открытых ячеек** — по порогам игрового `DelusionEquipment.CalculateSpellSlots()`
  (`20/30/40/50/60` → `+1` ячейка, ячейка 0 всегда открыта):

  ```
  availableCount = 1 + clamp(floor(casting / 10) − 1, 0, 5)
  ```

  | `casting` | 0–19 | 20–29 | 30–39 | 40–49 | 50–59 | ≥60 |
  |---|---|---|---|---|---|---|
  | Открыто ячеек | 1 | 2 | 3 | 4 | 5 | 6 |

  Страница рисует первые `availableCount` ячеек доступными, остальные — заблокированными.

Если массив недоступен, имеет неверную длину или чтение падает, возвращается
`SpellSlotSnapshot.Unavailable` с причиной (каждое чтение игрового поля — в `try/catch`).
Подробности probe: [`SPELL-PROBE-REPORT.md`](../../docs/assets/SPELL-PROBE-REPORT.md).

## Извлечение иконок

[`QuickSlotSpriteProvider.TryGetDataUrl`](../src/game-adapter/QuickSlotSpriteProvider.cs:14):

1. Берёт спрайт предмета (`ReturnItemSprite`). Отклоняет упакованные атласы с поворотом.
2. Проверяет прямоугольник `textureRect`: положительные размеры, попадание в текстуру, не более
   128×128 пикселей.
3. Строит ключ кеша: `Sprite.GetInstanceID()`, `Texture.GetInstanceID()`, `Texture.updateCount`,
   координаты и размеры прямоугольника.
4. При попадании в кеш возвращает готовый data URL.
5. Иначе копирует текстуру в `RenderTexture`, читает пиксели, переворачивает по вертикали,
   кодирует в PNG ([`PngEncoder`](../src/game-adapter/PngEncoder.cs:8)) и кладёт в кеш.

### Кеш иконок

- **Ключ** учитывает фактическую идентичность спрайта и текстуры, а также `updateCount` — при
  изменении текстуры запись инвалидируется.
- **Ограничение** — 64 записи, вытеснение по LRU.
- **Ошибки не кешируются**: временный сбой возвращает `null`, но не запоминается, поэтому следующая
  попытка снова попробует прочитать спрайт.
- **Очистка** (`Clear`) вызывается при недоступном регионе, смене игрового контекста, ошибке чтения
  состояния и выгрузке плагина.

### Спрайты карточек

[`CardSpriteProvider.TryRead`](../src/game-adapter/CardSpriteProvider.cs:42) читает статичные UI-спрайты
страницы экипировки (`equipmentPanel`) один раз на игровой контекст и кеширует их:

- из первой ячейки `itemSlot_*` — фон слота (`slot` = `testButton`), подсветку активной ячейки
  (`slot-active` = `testButton_Selected`) и плейсхолдер пустой ячейки предмета (`placeholder` =
  `IconUsable`);
- из сетки заклинаний (`Tab2_Spells` на той же странице) — плейсхолдер пустой доступной ячейки
  заклинания (`spell-placeholder` = `IconSpells`) и крестик заблокированной ячейки
  (`spell-locked` = `EmblemCross`).

Спрайты заклинаний читаются из дочернего `icon*`-объекта ячеек `SpellSlot_*` / `DummySpell_*`. Если
спрайт недоступен (старая версия игры), страница откатывается на `placeholder` и нарисованный в JS
крестик.

## Карта

[`DreadDelusionV1Reader.ReadMap`](../src/game-adapter/DreadDelusionV1Reader.cs:108) читается из того
же `SlowUpdate`-хука, что и ресурсы:

1. Берёт `DelusionBooks.instance.mapUI`; если `null` — возвращает `null`.
2. Читает закешированные ассеты (спрайты + раскладка) и состояние открытия регионов через
   [`MapSpriteProvider`](../src/game-adapter/MapSpriteProvider.cs:17).
3. Читает закешированные метки и их состояние открытия через
   [`MapLandmarkProvider`](../src/game-adapter/MapLandmarkProvider.cs:26).
4. Находит `GetPlayerMapPos` и читает `southPercentage`/`westPercentage`.
5. Читает `hasCompass`.

Спрайты и раскладка регионов статичны для игрового контекста, поэтому извлекаются **один раз** и
кешируются по `contextId`; на каждом тике читается только `activeSelf` регионов и позиция игрока.
В отличие от иконок предметов, лимита 128×128 нет — крупные спрайты даунскейлятся, чтобы уложиться
в лимит строки транспорта. Подробнее: [`map.md`](map.md).

> Кеш спрайтов карты **не** очищается, когда регион ещё не загружен: иначе спрайты переизвлекались
> бы на каждом тике до загрузки сохранения. Этот путь чистит только кеш иконок ячеек
> ([`ClearQuickSlots`](../src/game-adapter/DreadDelusionV1Reader.cs:28)).

### Метки локаций

[`MapLandmarkProvider`](../src/game-adapter/MapLandmarkProvider.cs:26) извлекает метки локаций
(спрайт, прямоугольник и локализованное название) и кеширует их по `contextId`:

- **Источник** — дети `MapUserInterface.landmarkParent` (`LandmarksParent`, 47 шт.). Массив
  `landmarks` — подмножество с дубликатом, поэтому используется контейнер; дубликаты по `Id`
  отбрасываются.
- **ID** — `MapLandmark.mouseOverTooltip.titleKey` (стабильный ключ, например `LMRK_BELLTOWER`).
- **Название** — `DelusionTextFiles.instance.GetText(titleKey)` (работает до открытия карты и для
  неактивных меток); fallback — статическая таблица `titleKey → название` на 47 записей, затем сам
  `titleKey`.
- **Раскладка** — центр в локальном пространстве контейнера (`container.InverseTransformPoint`) и
  [`MapLayout.Compute`](../src/game-adapter/MapLayout.cs:18), как у регионов; спрайт — под-прямоугольник
  `textureRect` текстуры 150×150.
- **Состояние открытия** — `activeSelf` метки-`GameObject`; читается на каждом тике
  ([`ReadOpen`](../src/game-adapter/MapLandmarkProvider.cs:104)).
- **Ограничение размера** — спрайт кодируется через
  [`MapSpriteProvider.EncodeBounded`](../src/game-adapter/MapSpriteProvider.cs:144) с тем же лимитом
  900 000 символов Base64 (даунскейл при превышении).
- **Сброс** — [`ClearContext`](../src/game-adapter/DreadDelusionV1Reader.cs:20) сбрасывает кеш меток
  вместе с кешем регионов.

## Выполнение команды

[`DreadDelusionV1Reader.Use`](../src/game-adapter/DreadDelusionV1Reader.cs:33) выполняет строгую
последовательность проверок, прежде чем вызвать игровое действие:

1. **Состояние мира**: `characterStats`, `DelusionPlayerActions`, `DelusionRegions` доступны;
   регион загружен; игрок активен (`CheckIfPlayerActive`); `Time.timeScale != 0`; команда не истекла.
2. **Состояние ячеек**: массив из 6 элементов; снимок доступен; `state.Version == command.StateVersion`.
3. **Предмет**: в ячейке `command.Index` лежит предмет с совпадающими `itemInstanceID` и `itemID`.
4. **Активный слот**: если `itemQuickSlot != command.Index`, слот переключается через
   `DelusionEquipment.SwitchItem` (не более 6 раз), затем проверка повторяется.
5. **Действие**: для `quick_select` на этом всё — ячейка стала текущей быстрой ячейкой игры
   (первый тап по карточке). Для `quick_use` дополнительно вызывается
   `DelusionPlayerActions.QuickUseItem` (второй тап по активной карточке).

Если любая проверка не проходит, команда отклоняется (`ok: false`) без побочных эффектов. Это
защищает от использования не того предмета при устаревшем состоянии.

**`spell_select`** обрабатывается отдельной веткой
([`SelectSpell`](../src/game-adapter/DreadDelusionV1Reader.cs:69)) с той же защитой: проверяются
состояние мира, доступность снимка заклинаний и совпадение `spellSlots.version` с `stateVersion`,
наличие ожидаемого заклинания в ячейке `index`, затем ячейка переключается через
`DelusionEquipment.SwitchSpell` (не более 6 раз) до совпадения с `CharacterStats.spellQuickSlot`.
Каста нет — команда только делает ячейку текущей (одношаговое взаимодействие, MVP).

## Защита от повторов и устаревания

- **TTL**: команда содержит `expiresAtMs`; просроченные отбрасываются при приёме и при выполнении.
- **Дедупликация**: `CommandDeduplicator` не принимает повторный `requestId` в течение 10 секунд.
- **Версия состояния**: `stateVersion` связывает команду со снимком, на котором она основана.
- **Очередь**: не более 32 команд; обрабатывается по одной за кадр.

## Ограничения адаптера

- Адаптер привязан к типам Dread Delusion (`DelusionStats`, `DelusionEquipment`,
  `DelusionPlayerActions`, `DelusionRegions`). Для другой игры нужен свой адаптер.
- `QuickUseItem` использует **текущий** активный слот; выбор конкретного предмета выполняется
  переключением слота, а не прямой адресацией. Поэтому взаимодействие с карточкой двухшаговое:
  `quick_select` делает ячейку текущей, `quick_use` использует предмет в ней.
- Иконки крупнее 128×128 не передаются.
- Ячейки заклинаний читаются из `DelusionEquipment.eqpSpells`; число открытых ячеек зависит от
  навыка «Колдовство» (`CharacterStats.casting`), а не от содержимого массива.
- Спрайты карты крупнее лимита строки транспорта даунскейлятся (box-фильтр).
- Метки локаций извлекаются из детей `landmarkParent`; ID — `titleKey`, название —
  `DelusionTextFiles.GetText` с fallback-таблицей на 47 записей.
- Семантика игровых действий (анимация, эффект, расход) не проверяется адаптером — он лишь
  вызывает игровой метод и сообщает результат вызова.
