# Протокол

Обмен между игровым плагином и страницей идёт по локальному TCP-соединению. Каждое сообщение —
**одна строка JSON** в кодировке UTF-8, разделитель строк — `\n` (LF).

## Транспорт

| Параметр | Значение |
|---|---|
| Адрес | `127.0.0.1:20001` (из [`companion.json`](../packages/dreaddelusion/companion.json:10)) |
| Роль | DroidDeck слушает (`listen`), плагин подключается клиентом |
| Фрейминг | построчный (`lines`), LF |
| Кодировка | UTF-8 |
| Аутентификация | первая строка соединения — токен |
| Порт | `DROIDDECK_COMPANION_PORT` (по умолчанию `20001`) |
| Токен | `DROIDDECK_COMPANION_TOKEN` |

### Токен

Первая строка, отправляемая плагином после подключения, — секрет из переменной окружения
`DROIDDECK_COMPANION_TOKEN`. DroidDeck проверяет его в течение 3 секунд и закрывает соединение при
несовпадении. Токен не должен содержать переводов строк.

### Ограничения размера

- Плагин отбрасывает входящие строки длиннее 8192 байт.
- DroidDeck отбрасывает строки длиннее 1 МиБ.
- Иконка в снимке ограничена 900 000 символов Base64 (проверка на странице).
- Фон карты (`map_background`) идёт в полном разрешении и режется на чанки ≤ 800 000 символов, чтобы
  каждая строка укладывалась в лимит DroidDeck.

### Переподключение

При разрыве плагин переподключается с экспоненциальной задержкой от 250 мс до 5 с. После
подключения повторно отправляется **последний** снимок, чтобы страница восстановила состояние.

## Общие поля

Все сообщения содержат:

| Поле | Тип | Описание |
|---|---|---|
| `v` | число | Версия протокола. Текущая — `1`. Несовпадение → сообщение отклоняется |
| `type` | строка | Тип сообщения |

## Сообщения

### `dd_state` — снимок состояния (игра → страница)

Отправляется при изменении состояния. Формируется в
[`StateSerializer`](../src/protocol/StateSerializer.cs:9).

```json
{
  "v": 1,
  "type": "dd_state",
  "seq": 42,
  "play": true,
  "resources": {
    "health":  { "current": 112, "max": 101 },
    "magic":   { "current": 123, "max": 112 },
    "stamina": { "current": 24,  "max": 120 }
  },
  "quickSlots": {
    "available": true,
    "activeIndex": 2,
    "version": 7,
    "reason": null,
    "slots": [
      { "instanceId": "…", "itemId": "throwableKnife", "name": "Метательный нож",
        "rarity": "Poor", "amount": 67, "stackable": true, "icon": "data:image/png;base64,…" },
      null, null, null, null, null
    ]
  },
  "spellSlots": {
    "available": true,
    "activeIndex": 2,
    "availableCount": 4,
    "version": 3,
    "reason": null,
    "slots": [
      { "instanceId": "spellHome", "itemId": "spellHome", "name": "Возвращение Домой",
        "rarity": "Poor", "amount": 1, "stackable": false, "icon": "data:image/png;base64,…" },
      null,
      { "instanceId": "spellCharm", "itemId": "spellCharm", "name": "Обольщение",
        "rarity": "Poor", "amount": 1, "stackable": false, "icon": "data:image/png;base64,…" },
      null, null, null
    ]
  }
}
```

| Поле | Тип | Описание |
|---|---|---|
| `seq` | целое ≥ 0 | Монотонный номер снимка. Страница игнорирует `seq` не больше последнего |
| `play` | bool | `false` — игра не в активном регионе; страница показывает «загрузка» |
| `resources` | объект | `health`/`magic`/`stamina`; каждое значение — `{current, max}` или `null`. Плагин продолжает их слать, но страница их **игнорирует** (первая вкладка показывает только карточки) |
| `quickSlots.available` | bool | Доступны ли быстрые ячейки |
| `quickSlots.activeIndex` | целое 0–5 или `null` | Индекс активной ячейки |
| `quickSlots.version` | целое | Версия содержимого ячеек; увеличивается только при изменении |
| `quickSlots.reason` | строка или `null` | Причина недоступности |
| `quickSlots.slots` | массив из 6 или `null` | Ячейки; `null` — пустая ячейка |
| `slots[].instanceId` | строка | Идентификатор экземпляра предмета |
| `slots[].itemId` | строка | Игровой идентификатор предмета |
| `slots[].name` | строка | Отображаемое имя |
| `slots[].rarity` | строка | Редкость |
| `slots[].amount` | целое | Количество |
| `slots[].stackable` | bool | `Item.isStackable`: предмет стакается (зелья, метательные ножи). Необязательное: старый плагин его не шлёт, страница трактует отсутствие как `false` |
| `slots[].icon` | строка или `null` | PNG data URL |
| `spellSlots.available` | bool | Доступны ли карточки заклинаний |
| `spellSlots.activeIndex` | целое 0–5 | Индекс активной ячейки заклинаний (`CharacterStats.spellQuickSlot`) |
| `spellSlots.availableCount` | целое 1–6 | Сколько из 6 ячеек открыто навыком «Колдовство» (`CharacterStats.casting`); остальные страница рисует заблокированными |
| `spellSlots.version` | целое | Версия содержимого ячеек заклинаний; увеличивается только при изменении |
| `spellSlots.reason` | строка или `null` | Причина недоступности |
| `spellSlots.slots` | массив из 6 или `null` | Ячейки заклинаний; `null` — пустая ячейка. Поля элемента те же, что у `quickSlots.slots[]` (`instanceId`, `itemId`, `name`, `rarity`, `amount`, `stackable`, `icon`) |

Когда `play` = `false`, поля `resources`, `quickSlots` и `spellSlots` могут отсутствовать.

Снимок отправляется только при изменении — сразу, без окна частоты. Если изменения приходят
быстрее, чем транспорт успевает их записать, хранится и уходит только **последний** снимок
(latest-wins), поэтому номера `seq` могут идти с пропусками — это нормально: страница всё равно
принимает только `seq` больше последнего.

### `map_assets` — раскладка карты (игра → страница, один раз)

Формируется в [`StateSerializer.SerializeMapAssets`](../src/protocol/StateSerializer.cs:31).
Отправляется один раз при появлении карты (и повторно после переподключения). Содержит только
раскладку — спрайты идут отдельными сообщениями `map_asset`, потому что суммарный payload
(~4 МБ Base64) превышает лимит строки DroidDeck (1 МиБ).

```json
{
  "v": 1, "type": "map_assets",
  "cacheKey": "dd-assets-1:0.5.0",
  "width": 4500, "height": 4500,
  "regions": [
    { "id": "hallowMid", "x": 2001, "y": 1894.7, "w": 436.4, "h": 758.8,
      "rotation": 0, "scaleX": 1, "scaleY": 1 }
  ]
}
```

| Поле | Тип | Описание |
|---|---|---|
| `cacheKey` | строка | Ключ кэша статических ассетов (см. «Рукопожатие ассетов»); `""` — старый плагин |
| `width` / `height` | целое | Размер контейнера `Map_Full` (4500×4500) |
| `regions[].id` | строка | Идентификатор региона (совпадает с `map_asset.id`) |
| `regions[].x` / `y` | число | Левый верхний угол экранного прямоугольника спрайта региона в системе координат с началом в левом верхнем углу (x вправо, y вниз), в тех же единицах, что `width`/`height` |
| `regions[].w` / `h` | число | Размер экранного прямоугольника спрайта (`textureRect × sizeDelta/textureSize`; слот `sizeDelta` равен `textureSize × 1.5`). Страница растягивает спрайт на этот прямоугольник |
| `regions[].rotation` | число | `eulerZ` (у всех регионов `0`) |
| `regions[].scaleX` / `scaleY` | число | `localScale` (у всех регионов `1`) |

### `map_asset` — спрайт региона (игра → страница, один раз на регион)

Формируется в [`StateSerializer.SerializeMapAsset`](../src/protocol/StateSerializer.cs:47).

```json
{ "v": 1, "type": "map_asset", "id": "hallowMid", "icon": "data:image/png;base64,…" }
```

| Поле | Тип | Описание |
|---|---|---|
| `id` | строка | Идентификатор региона (связывает с `map_assets.regions[].id`) |
| `icon` | строка | PNG data URL спрайта региона, ≤ 900 000 символов Base64 |

### `map_background` — фон карты (игра → страница, один раз, чанками)

Формируется в
[`StateSerializer.SerializeMapBackgroundChunks`](../src/protocol/StateSerializer.cs:52). Отправляется
один раз при появлении карты (и повторно после переподключения), в том же блоке, что и `map_assets`.
Содержит спрайт пергаментного фона карты (`map_incomplete` на `Map_Full`) в **полном разрешении**.
Фон растянут на всю карту, поэтому даунскейл был бы заметен; чтобы уложиться в лимит строки, его PNG
data URL не уменьшается, а режется на **чанки** (≤ 800 000 символов) — несколько сообщений
`map_background` с `index`/`total`, которые страница собирает обратно по порядку.

```json
{ "v": 1, "type": "map_background", "index": 0, "total": 3, "data": "data:image/png;base64,…" }
```

| Поле | Тип | Описание |
|---|---|---|
| `index` | целое | Номер чанка, `0 ≤ index < total` |
| `total` | целое ≥ 1 | Общее число чанков |
| `data` | строка | Часть PNG data URL фона (печатные ASCII-символы); склеенные по порядку чанки дают полный `data:image/png;base64,…` |

Страница собирает чанки в `map.background` и рисует фон на canvas в координатах контейнера
`(0, 0, width, height)` **под** спрайтами регионов, поэтому он панорамируется и масштабируется вместе
с картой. Если спрайт недоступен (старая версия игры), сообщение не отправляется, и показывается
цветовой фолбэк из токена `--map-bg`. Для совместимости принимается и легаси-форма с одним полем
`icon`. Фон — часть статических ассетов, поэтому участвует в сравнении `AssetsEqual`.

### `map_landmarks` — раскладка меток локаций (игра → страница, один раз)

Формируется в [`StateSerializer.SerializeMapLandmarks`](../src/protocol/StateSerializer.cs:57).
Отправляется один раз при появлении карты (и повторно после переподключения), в том же блоке, что и
`map_assets`. Содержит только раскладку — спрайты идут отдельными сообщениями `map_landmark`.

```json
{
  "v": 1, "type": "map_landmarks",
  "landmarks": [
    { "id": "LMRK_BELLTOWER", "name": "Колокольня", "x": 1200.5, "y": 800.2, "w": 24, "h": 24,
      "rotation": 0, "scaleX": 1, "scaleY": 1 }
  ]
}
```

| Поле | Тип | Описание |
|---|---|---|
| `landmarks[].id` | строка | Стабильный ID метки (`MapLandmark.mouseOverTooltip.titleKey`, например `LMRK_BELLTOWER`); совпадает с `map_landmark.id` и с `map_state.openLandmarks[]` |
| `landmarks[].name` | строка | Локализованное название (`DelusionTextFiles.GetText` или fallback-таблица) |
| `landmarks[].x` / `y` | число | Левый верхний угол экранного прямоугольника спрайта метки в системе координат с началом в левом верхнем углу (x вправо, y вниз), в тех же единицах, что `map_assets.width`/`height` |
| `landmarks[].w` / `h` | число | Размер экранного прямоугольника спрайта метки |
| `landmarks[].rotation` | число | `eulerZ` (у меток `0`) |
| `landmarks[].scaleX` / `scaleY` | число | `localScale` (у меток `1`) |

### `map_landmark` — спрайт метки (игра → страница, один раз на метку)

Формируется в [`StateSerializer.SerializeMapLandmark`](../src/protocol/StateSerializer.cs:73).

```json
{ "v": 1, "type": "map_landmark", "id": "LMRK_BELLTOWER", "icon": "data:image/png;base64,…" }
```

| Поле | Тип | Описание |
|---|---|---|
| `id` | строка | Идентификатор метки (связывает с `map_landmarks.landmarks[].id`) |
| `icon` | строка | PNG data URL спрайта метки, ≤ 900 000 символов Base64 |

### `map_player_icon` — спрайт маркера игрока (игра → страница, один раз)

Формируется в
[`StateSerializer.SerializeMapPlayerIcon`](../src/protocol/StateSerializer.cs:113). Отправляется один
раз при появлении карты (и повторно после переподключения), в том же блоке, что и `map_assets`.
Содержит спрайт маркера игрока (`MapUserInterface.playerIcon`, красный квадрат с крестом) и его
размер в координатах контейнера. Страница рисует спрайт **по центру** позиции игрока
(`player.south`/`west`) размером `w×h`, поэтому маркер масштабируется вместе с картой и метками
локаций. Если спрайт недоступен (старая версия игры), сообщение не отправляется, и рисуется
фолбэк-кружок.

```json
{ "v": 1, "type": "map_player_icon", "icon": "data:image/png;base64,…", "w": 50, "h": 50 }
```

| Поле | Тип | Описание |
|---|---|---|
| `icon` | строка | PNG data URL спрайта маркера игрока, ≤ 900 000 символов Base64 |
| `w` / `h` | число > 0 | Размер маркера в координатах контейнера (`playerIconRect.sizeDelta`, родитель `Map_Full`) |

### `map_state` — состояние карты (игра → страница, при изменении и после переподключения)

Формируется в [`StateSerializer.SerializeMapState`](../src/protocol/StateSerializer.cs:81).

```json
{
  "v": 1, "type": "map_state",
  "open": ["hallowMid", "hallowEast", "hallowSouth", "pwyllNorth", "pwyllWest"],
  "openLandmarks": ["LMRK_BELLTOWER", "LMRK_TOWER"],
  "player": { "south": 0.5618456, "west": 0.50116897 },
  "hasCompass": 1
}
```

| Поле | Тип | Описание |
|---|---|---|
| `open` | массив строк | `id` регионов с `activeSelf = true` (видимые на карте) |
| `openLandmarks` | массив строк | `id` меток с `activeSelf = true` (видимые на карте). Необязательное: старый плагин его не шлёт, страница трактует отсутствие как пустой список |
| `player.south` | число 0–1 | `GetPlayerMapPos.southPercentage` (доля по оси юг) |
| `player.west` | число 0–1 | `GetPlayerMapPos.westPercentage` (доля по оси запад) |
| `hasCompass` | целое | `MapUserInterface.hasCompass` (0/1) |

**Позиция игрока в координатах контейнера** (та же система, что у `regions[].x/y`):

```
playerX = (1 - west) * width
playerY = south * height
```

**Отрисовка регионов:** у всех регионов `Image.preserveAspect = true` и `type = Simple`, поэтому
спрайт вписывается в слот `(x, y, w, h)` с сохранением пропорций (натуральный размер берётся из
PNG). `south`/`west` валидны только после первого открытия карты за сессию (до этого — `0`).

### `card_assets` — раскладка карточек предметов (игра → страница, один раз)

Формируется в [`StateSerializer.SerializeCardAssets`](../src/protocol/StateSerializer.cs:161).
Отправляется один раз при появлении ассетов карточек (и повторно после переподключения). Содержит
только список id спрайтов — сами спрайты идут отдельными сообщениями `card_asset`.

```json
{ "v": 1, "type": "card_assets", "cacheKey": "dd-assets-1:0.5.0", "sprites": [ { "id": "slot" } ] }
```

| Поле | Тип | Описание |
|---|---|---|
| `cacheKey` | строка | Ключ кэша статических ассетов (см. «Рукопожатие ассетов»); `""` — старый плагин |
| `sprites[].id` | строка | Идентификатор спрайта карточки (совпадает с `card_asset.id`): `slot`, `slot-active`, `placeholder`, `spell-placeholder`, `spell-locked` |

### `card_asset` — спрайт карточки (игра → страница, один раз на спрайт)

Формируется в [`StateSerializer.SerializeCardAsset`](../src/protocol/StateSerializer.cs:170).

```json
{ "v": 1, "type": "card_asset", "id": "slot", "icon": "data:image/png;base64,…" }
```

| Поле | Тип | Описание |
|---|---|---|
| `id` | строка | Идентификатор спрайта (связывает с `card_assets.sprites[].id`) |
| `icon` | строка | PNG data URL спрайта, ≤ 900 000 символов Base64 |

Идентификаторы карточек (все — игровые UI-спрайты, извлекаются в рантайме через
[`CardSpriteProvider`](../src/game-adapter/CardSpriteProvider.cs:1) и кешируются на игровой контекст):

| `id` | Спрайт игры | Назначение |
|---|---|---|
| `slot` | `testButton` (70×70, Sliced) | фон ячейки карточки |
| `slot-active` | `testButton_Selected` (70×70, Sliced) | подсветка активной ячейки |
| `placeholder` | `IconUsable` | плейсхолдер пустой ячейки предмета |
| `spell-placeholder` | `IconSpells` (`ICONS_25pix`, 25×25) | плейсхолдер пустой доступной ячейки заклинания |
| `spell-locked` | `EmblemCross` (`ICONS_40pix`, 40×40) | крестик заблокированной ячейки заклинания |

Спрайты `spell-placeholder` и `spell-locked` читаются из сетки заклинаний (`Tab2_Spells`) на той же
странице экипировки. Если спрайт не найден (старая версия игры), страница откатывается на
`placeholder` (для пустой ячейки) и на нарисованный в JS крестик (для заблокированной).

### `journal_assets` — раскладка журнала (игра → страница, один раз)

Формируется в [`StateSerializer.SerializeJournalAssets`](../src/protocol/StateSerializer.cs:161).
Отправляется один раз при появлении ассетов журнала (и повторно после переподключения). Содержит
только раскладку — спрайты идут отдельными сообщениями `journal_asset`.

```json
{ "v": 1, "type": "journal_assets", "cacheKey": "dd-assets-1:0.5.0",
  "frameWidth": 413, "frameHeight": 336, "tabs": [ { "id": "inventory" } ] }
```

| Поле | Тип | Описание |
|---|---|---|
| `cacheKey` | строка | Ключ кэша статических ассетов (см. «Рукопожатие ассетов»); `""` — старый плагин |
| `frameWidth` / `frameHeight` | число > 0 | Размер рамки журнала (соотношение сторон) |
| `tabs[].id` | строка | Идентификатор вкладки (совпадает с `journal_asset.id`) |

### `journal_asset` — спрайт журнала (игра → страница, один раз на спрайт)

Формируется в [`StateSerializer.SerializeJournalAsset`](../src/protocol/StateSerializer.cs:173).

```json
{ "v": 1, "type": "journal_asset", "id": "frame", "icon": "data:image/png;base64,…" }
```

| Поле | Тип | Описание |
|---|---|---|
| `id` | строка | Идентификатор спрайта: `frame` или id вкладки |
| `icon` | строка | PNG data URL спрайта, ≤ 900 000 символов Base64 |

### `assets_hello` — рукопожатие ассетов (страница → игра)

Отправляется страницей **один раз на соединение**, сразу после статуса `connected` (при каждом новом
соединении — заново). Сообщает игре, какие статические ассеты у страницы уже есть в кэше, чтобы игра
не извлекала и не пересылала их. Разбирается в
[`AssetsHello.TryParse`](../src/protocol/AssetCache.cs:83).

```json
{ "v": 1, "type": "assets_hello", "cacheKey": "dd-assets-1:0.5.0", "have": ["map", "journal", "cards"] }
```

| Поле | Тип | Описание |
|---|---|---|
| `cacheKey` | строка | Ключ, под которым у страницы лежат ассеты (`""` — кэша нет) |
| `have` | массив строк | Группы ассетов, реально имеющиеся в кэше для этого ключа: `map`, `journal`, `cards` |

`have: []` (или отсутствие поля) означает, что страница не может пропустить ни одну группу — игра
шлёт всё как обычно. Пустой `cacheKey` (`""`) не совпадёт с ключом игры, поэтому пересылка тоже
гарантирована. Разбор терпим к порядку полей, пробелам и неизвестным полям; лимиты — строка ≤ 4096
символов, ≤ 16 элементов `have`, имя группы ≤ 32 символов.

### `command` — команда ячейки (страница → игра)

Формируется в [`app.js`](../packages/dreaddelusion/page/app.js:3), разбирается в
[`UseCommand`](../src/protocol/UseCommand.cs:7). Взаимодействие с карточкой предмета
**двухшаговое**, с карточкой заклинания — **одношаговое**:

- **`quick_select`** — первый тап по неактивной карточке предмета: делает ячейку текущей быстрой
  ячейкой игры (игровой эффект, без использования предмета);
- **`quick_use`** — тап по уже активной карточке предмета: использует предмет в текущей ячейке;
- **`spell_select`** — тап по карточке заклинания: делает ячейку текущей быстрой ячейкой
  заклинаний игры (`CharacterStats.spellQuickSlot`), без каста (MVP — только выбор слота).

```json
{
  "v": 1,
  "type": "command",
  "command": "quick_use",
  "requestId": "3f2a…",
  "index": 2,
  "itemId": "throwableKnife",
  "instanceId": "…",
  "stateVersion": 7,
  "expiresAtMs": 1797753000000
}
```

| Поле | Тип | Описание |
|---|---|---|
| `command` | строка | `quick_select` (сделать ячейку предмета активной), `quick_use` (использовать предмет) или `spell_select` (сделать ячейку заклинания активной) |
| `requestId` | строка | Уникальный идентификатор запроса (для дедупликации и ответа) |
| `index` | целое 0–5 | Индекс ячейки |
| `itemId` | строка | Ожидаемый игровой идентификатор |
| `instanceId` | строка | Ожидаемый идентификатор экземпляра |
| `stateVersion` | целое ≥ 0 | Версия ячеек, на которой основана команда (`quickSlots.version` для предметов, `spellSlots.version` для заклинаний) |
| `expiresAtMs` | целое | Unix-время в мс; после истечения команда отклоняется |

**Валидация на стороне плагина** ([`UseCommand.TryParse`](../src/protocol/UseCommand.cs:7)):
`v == 1`, `type == "command"`, `command` — `quick_select`, `quick_use` или `spell_select`,
непустые `requestId`/`itemId`/`instanceId`, `index` в диапазоне 0–5, `stateVersion ≥ 0`. При
отсутствии `expiresAtMs` подставляется «сейчас + 5 с».

**Защита от повторов** ([`CommandDeduplicator`](../src/protocol/UseCommand.cs:29)): не более 32
уникальных `requestId` за 10 секунд; повторный `requestId` отклоняется. Очередь команд ограничена
32 элементами.

### `command_result` — результат команды (игра → страница)

Формируется в [`CompanionRuntime.Process`](../src/application/CompanionRuntime.cs:24).

```json
{ "v": 1, "type": "command_result", "requestId": "3f2a…", "ok": true, "reason": null }
```

| Поле | Тип | Описание |
|---|---|---|
| `requestId` | строка | Идентификатор исходной команды |
| `ok` | bool | Успешно ли выполнено действие |
| `reason` | строка или `null` | Причина отказа (`"rejected"`) |

При `ok:false` страница откатывает оптимистичную подсветку к фактической активной ячейке игры:
для `quick_select` — [`rollbackSelection`](../packages/dreaddelusion/page/inventory-view.js:211),
для `spell_select` — [`rollbackSpellSelection`](../packages/dreaddelusion/page/inventory-view.js:221).
Так ряд карточек не остаётся рассинхронизированным с игрой, если команда отклонена.

### `dd_status` — статус (зарезервировано)

Страница умеет принимать сообщение `dd_status` со статусом `loading` / `ready` / `unavailable`
(см. [`protocol.js`](../packages/dreaddelusion/page/protocol.js:8)), но текущий плагин его **не
отправляет**. Тип оставлен для совместимости.

## Рукопожатие ассетов

Ключ кэша игры — `AssetCache.Generation + ":" + PluginVersion` (например `dd-assets-1:0.5.0`).
`Generation` (`dd-assets-1`) инкрементируется при изменении логики извлечения или набора ассетов;
`PluginVersion` — текущая версия плагина, поэтому **обновление компаньона автоматически инвалидирует
кэш страницы**. Ключ передаётся в каждом сообщении `map_assets`/`journal_assets`/`card_assets` и
эхо-возвращается страницей в `assets_hello`.

Игра пропускает извлечение и отправку группы, если `assets_hello.cacheKey` совпал с её ключом и
группа есть в `have`. Динамическое состояние (`map_state`, `dd_state`) при этом отправляется всегда.

**Grace-период.** После подключения игра ждёт `assets_hello` 1500 мс. Если он не пришёл за это
время, страница считается «старой» и ассеты отправляются как раньше. При получении `assets_hello`
решение принимается немедленно. Состояние рукопожатия сбрасывается при смене эпохи соединения
(`ConnectionEpoch`), то есть при каждом переподключении.

| Сторона | Поведение |
|---|---|
| Старая страница (не шлёт `assets_hello`) | Grace-период истекает → полная пересылка ассетов |
| Старый плагин (не шлёт `cacheKey`) | Страница не может пропустить пересылку; кэш сохраняется под `""`, который не совпадёт с ключом игры → полная пересылка |

## Валидация на странице

[`DDProtocol.parse`](../packages/dreaddelusion/page/protocol.js:68) возвращает один из видов:

| Вид | Когда |
|---|---|
| `error` | Невалидный JSON, неверная версия, нарушение типов/диапазонов |
| `ignore` | Неизвестный `type` или неизвестный статус |
| `status` | Корректный `dd_status` |
| `state` | Корректный `dd_state` |
| `map_assets` | Корректный `map_assets` |
| `map_asset` | Корректный `map_asset` |
| `map_background` | Корректный `map_background` |
| `map_landmarks` | Корректный `map_landmarks` |
| `map_landmark` | Корректный `map_landmark` |
| `map_player_icon` | Корректный `map_player_icon` |
| `map_state` | Корректный `map_state` |
| `card_assets` | Корректный `card_assets` |
| `card_asset` | Корректный `card_asset` |

Проверки `dd_state`: `seq` — безопасное целое ≥ 0; `play` — bool; `quickSlots.version` — безопасное
целое; `slots` — массив из 6 элементов; `activeIndex` — `null` или 0–5; `icon` — только
`data:image/png;base64,…` (внешние URL отклоняются). Поле `resources` не разбирается и не
валидируется.

`spellSlots` разбирается так же, как `quickSlots` ([`parseSpellSlots`](../packages/dreaddelusion/page/protocol.js:134)):
`available` — bool, `version` — безопасное целое, `slots` — массив из 6 элементов, `activeIndex` —
0–5, `availableCount` — целое 0–6. Отсутствие поля трактуется как «старый плагин» (карточки
заклинаний недоступны), а не как ошибка.

Проверки карты: `map_assets` — `width`/`height` конечны и > 0, `regions[]` с непустым `id` и
конечными `x/y/w/h` (`w/h > 0`), `rotation`/`scaleX`/`scaleY`; `map_asset` — непустой `id` и `icon`
(тот же формат, что у иконок ячеек); `map_background` — `index`/`total` (целые, `0 ≤ index < total`) и
непустой `data` из печатных ASCII-символов (либо легаси `icon` того же формата, что у иконок);
`map_player_icon` — `icon` (тот же формат, что у иконок ячеек) и конечные `w`/`h` (`> 0`);
`map_state` — `open` массив строк, `player.south`/`west` числа 0–1, `hasCompass` 0/1.

Проверки карточек: `card_assets` — `sprites` массив записей с непустым `id`; `card_asset` —
непустой `id` и `icon` (тот же формат, что у иконок ячеек).

Поле `cacheKey` в `map_assets`/`journal_assets`/`card_assets` необязательно: отсутствие или нестроковое
значение трактуется как `""` (старый плагин), а не как ошибка.

Проверки меток **мягкие** (не роняют кадр): `map_landmarks` — `landmarks` необязателен; запись с
непустым `id`, конечными `x/y/w/h` (`w/h > 0`) и конечными `rotation`/`scaleX`/`scaleY` принимается,
иначе пропускается; `name` необязателен (по умолчанию пустая строка). `map_landmark` — непустой `id`
и `icon` (тот же формат, что у иконок ячеек). В `map_state` `openLandmarks` необязателен, нестроковые
элементы отбрасываются.

## Версионирование

Поле `v` фиксирует версию протокола. При несовпадении сообщение отклоняется, а страница показывает
«Ошибка протокола или несовместимая версия». Для обратной совместимости отсутствие `quickSlots`
или `spellSlots` трактуется как «старый плагин» (соответствующие ячейки недоступны), а не как
ошибка.

## Примеры

Полный набор примеров сообщений — в
[`preview/sample.txt`](../packages/dreaddelusion/preview/sample.txt:1). Он используется офлайн-тестом
страницы.
