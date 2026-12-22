# Архитектура

Компаньон разделён на две независимые части, которые общаются по локальному TCP-соединению
строками JSON:

- **игровой плагин** — работает внутри Dread Delusion (Unity IL2CPP, BepInEx 6);
- **страница** — работает в WebView DroidDeck на нижнем экране.

Между ними стоит **мост DroidDeck** (`CompanionBridge`), который слушает TCP-порт и передаёт
сообщения в обе стороны.

## Компоненты

### Игровой плагин (`src/`)

| Компонент | Файл | Ответственность |
|---|---|---|
| `CompanionPlugin` | [`src/CompanionPlugin.cs`](../src/CompanionPlugin.cs:1) | Точка входа BepInEx, установка Harmony-патчей, чтение окружения |
| `CompanionRuntime` | [`src/application/CompanionRuntime.cs`](../src/application/CompanionRuntime.cs:1) | Очередь команд, дедупликация, публикация снимков |
| `DreadDelusionV1Reader` | [`src/game-adapter/DreadDelusionV1Reader.cs`](../src/game-adapter/DreadDelusionV1Reader.cs:1) | Чтение состояния игры и выполнение команд |
| `QuickSlotSpriteProvider` | [`src/game-adapter/QuickSlotSpriteProvider.cs`](../src/game-adapter/QuickSlotSpriteProvider.cs:1) | Извлечение иконок из Unity-спрайтов + кеш |
| `CardSpriteProvider` | [`src/game-adapter/CardSpriteProvider.cs`](../src/game-adapter/CardSpriteProvider.cs:1) | Извлечение спрайтов карточек (фон слота `testButton`, подсветка `testButton_Selected`, плейсхолдеры `IconUsable`/`IconSpells`, крестик `EmblemCross`) + кеш |
| `MapSpriteProvider` | [`src/game-adapter/MapSpriteProvider.cs`](../src/game-adapter/MapSpriteProvider.cs:17) | Извлечение спрайтов и раскладки регионов карты + кеш |
| `MapLayout` / `SpritePixelReader` / `PixelResampler` | [`src/game-adapter/`](../src/game-adapter/) | Раскладка региона, чтение пикселей спрайта, даунскейл |
| `PngEncoder` | [`src/game-adapter/PngEncoder.cs`](../src/game-adapter/PngEncoder.cs:1) | Кодирование RGBA в PNG data URL |
| `TcpLineClient` | [`src/transport/TcpLineClient.cs`](../src/transport/TcpLineClient.cs:1) | TCP-клиент, построчный фрейминг, переподключение |
| `StateSerializer` | [`src/protocol/StateSerializer.cs`](../src/protocol/StateSerializer.cs:1) | Сериализация снимка в JSON |
| `UseCommand` / `CommandDeduplicator` | [`src/protocol/UseCommand.cs`](../src/protocol/UseCommand.cs:1) | Разбор команд и защита от повторов |
| `AssetCache` / `AssetsHello` | [`src/protocol/AssetCache.cs`](../src/protocol/AssetCache.cs:1) | Ключ кэша статических ассетов и разбор рукопожатия `assets_hello` |
| `ResourceSnapshot` / `QuickSlotSnapshot` / `SpellSlotSnapshot` | [`src/domain/`](../src/domain/) | Модели состояния (ресурсы, ячейки предметов, ячейки заклинаний) |
| `MapSnapshot` / `MapSnapshotComparer` | [`src/domain/`](../src/domain/) | Модель карты и раздельное сравнение ассетов/состояния |
| `CardSnapshot` | [`src/domain/CardSnapshot.cs`](../src/domain/CardSnapshot.cs:1) | Модель спрайтов карточек (предметы и заклинания: фон слота, подсветка, плейсхолдеры, крестик) |
| `ResourceSnapshotComparer` | [`src/domain/ResourceSnapshotComparer.cs`](../src/domain/ResourceSnapshotComparer.cs:1) | Структурное сравнение снимков |

### Страница (`packages/dreaddelusion/page/`)

| Компонент | Файл | Ответственность |
|---|---|---|
| `DDProtocol` | [`page/protocol.js`](../packages/dreaddelusion/page/protocol.js:1) | Разбор и валидация входящих сообщений |
| `DDStore` | [`page/state-store.js`](../packages/dreaddelusion/page/state-store.js:1) | Состояние страницы, порядок `seq`, статусы, данные карты; `hydrate`/`onAssets`/`assetsSnapshot` для кэша ассетов |
| `DDAssetCache` | [`page/asset-cache.js`](../packages/dreaddelusion/page/asset-cache.js:1) | IndexedDB-кэш статических ассетов (одна запись `current`) |
| `DDView` | [`page/resource-view.js`](../packages/dreaddelusion/page/resource-view.js:1) | Легаси-список ячеек (используется только тестами страницы) |
| `DDInventoryView` | [`page/inventory-view.js`](../packages/dreaddelusion/page/inventory-view.js:1) | Две строки карточек: заклинания (6 ячеек; заблокировано / пусто / заклинание / активно) и предметы (6 ячеек; пусто / предмет / активная) |
| `DDMapView` | [`page/map-view.js`](../packages/dreaddelusion/page/map-view.js:1) | Canvas-отрисовка карты, зум/пан |
| `DDBridge` | [`page/bridge-client.js`](../packages/dreaddelusion/page/bridge-client.js:1) | Подключение к `window.droiddeck` |
| `app.js` | [`page/app.js`](../packages/dreaddelusion/page/app.js:1) | Связывание: создание store, вкладки, отправка `quick_select`/`quick_use`/`spell_select` |

## Поток данных

### Публикация состояния (игра → страница)

```
DelusionStats.SlowUpdate (Unity main thread)
  └─ Harmony postfix → CompanionPlugin.OnStats
       └─ DreadDelusionV1Reader.Read
            ├─ characterStats → health / magic / stamina (страница их игнорирует)
            ├─ DelusionEquipment.eqpUseables → 6 ячеек предметов (+ Item.isStackable)
            │    └─ QuickSlotSpriteProvider.TryGetDataUrl (кеш)
            └─ DelusionEquipment.eqpSpells → 6 ячеек заклинаний
                 ├─ CharacterStats.spellQuickSlot → activeIndex
                 ├─ CharacterStats.casting → availableCount
                 └─ QuickSlotSpriteProvider.TryGetDataUrl (кеш)
       └─ CompanionRuntime.Publish
            ├─ ResourceSnapshotComparer.StructuralEquals  (нет изменений → выход)
            ├─ стабилизация версий ячеек предметов и заклинаний
            └─ StateSerializer.Serialize → TcpLineClient.Publish (latest-wins)
```

`TcpLineClient` держит только **последний** снимок и отправляет его в фоновом потоке. Промежуточные
снимки не накапливаются. Снимок отправляется **сразу при изменении** (без окна частоты), поэтому
страница получает максимально свежие значения. Чтение выполняется на каждом игровом тике — оно
дешёвое, так как иконки закешированы, а идентичные снимки не сериализуются.

### Поток данных заклинаний (игра → страница)

```
DreadDelusionV1Reader.ReadSpells (Unity main thread)
  ├─ DelusionEquipment.eqpSpells → 6 ячеек (QuickSlotItem)
  │    └─ QuickSlotSpriteProvider.TryGetDataUrl (кеш, ReturnItemSprite)
  ├─ CharacterStats.spellQuickSlot → activeIndex
  └─ CharacterStats.casting → availableCount = 1 + clamp(floor(casting/10) − 1, 0, 5)
       └─ SpellSlotSnapshot.Create (валидация инвариантов)
CompanionRuntime.Publish
  ├─ ResourceSnapshotComparer.SpellSlotsEqual  (нет изменений → версия не растёт)
  ├─ отдельный счётчик версии заклинаний (_spellVersion)
  └─ StateSerializer.Serialize → dd_state.spellSlots → TcpLineClient.Publish
Страница
  └─ DDProtocol.parseSpellSlots → DDStore.state.spellSlots → DDInventoryView (строка заклинаний)
```

Заклинания идут в том же снимке `dd_state`, что и предметы, но с **отдельным счётчиком версии**
(`spellSlots.version`): изменение заклинаний не сдвигает `quickSlots.version` и наоборот. Подробнее
о чтении: [`game-adapter.md`](game-adapter.md); о формате: [`protocol.md`](protocol.md).

### Публикация карты (игра → страница)

```
DelusionStats.SlowUpdate (Unity main thread)
  └─ Harmony postfix → CompanionPlugin.OnStats
       └─ DreadDelusionV1Reader.ReadMap
            ├─ DelusionBooks.mapUI → MapSpriteProvider.TryRead
            │    ├─ ассеты (спрайты + раскладка) — извлекаются один раз, кеш по contextId
            │    └─ activeSelf регионов → open
            └─ GetPlayerMapPos → south / west; mapUI.hasCompass
       └─ CompanionRuntime.PublishMap
            ├─ MapSnapshotComparer.AssetsEqual  (нет изменений → ассеты не шлются)
            │    └─ StateSerializer.SerializeMapAssets + SerializeMapAsset → TcpLineClient.Send
            └─ MapSnapshotComparer.StateEquals  (нет изменений → состояние не шлётся)
                 └─ StateSerializer.SerializeMapState → TcpLineClient.Send
```

Ассеты карты (`map_assets` + `map_asset`) уходят один раз при появлении карты и повторно после
переподключения; состояние (`map_state`) — при изменении и тоже повторно после переподключения.
Подробнее: [`map.md`](map.md).

### Выполнение команды (страница → игра)

```
Клик по ячейке (page)
  └─ DDBridge.send → window.droiddeck.send
       └─ CompanionBridge → TCP → TcpLineClient (фоновый поток)
            └─ CompanionRuntime.Receive
                 ├─ UseCommand.TryParse
                 ├─ проверка TTL (expiresAtMs)
                 └─ CommandDeduplicator.TryAccept → очередь
DelusionPlayerActions.Update (Unity main thread)
  └─ Harmony postfix → CompanionPlugin.OnUpdate
       └─ CompanionRuntime.Process (одна команда за кадр)
            └─ DreadDelusionV1Reader.Use
                 ├─ проверки региона / активности / timeScale / TTL
                 ├─ проверка ячейки, предмета и версии состояния
                 ├─ при необходимости SwitchItem
                 └─ QuickUseItem
            └─ TcpLineClient.Send → command_result
```

Команды обрабатываются **по одной за кадр** в главном потоке Unity — это исключает гонки с
игровой логикой.

### Кэш статических ассетов (страница ↔ игра)

Статические ассеты (карта, журнал, карточки) кэшируются на странице в IndexedDB, чтобы перезагрузка
рисовала их мгновенно и игра не извлекала спрайты заново. Ключ кэша принадлежит игре
([`AssetCache`](../src/protocol/AssetCache.cs:12)) и передаётся в каждом сообщении `*_assets`.

Загрузка страницы — мгновенный рендер без сети:

```
app.js
  ├─ DDAssetCache.load()            (IndexedDB dd-companion-assets / assets / "current")
  │    └─ { cacheKey, groups } | null
  ├─ DDStore.hydrate(cached)        (заполнить map/journal/cards и republish)
  │    └─ DDMapView / DDJournalView / DDInventoryView  → первый кадр из кэша
  └─ DDBridge.connect(store, getHello)
       └─ при статусе "connected" → assets_hello { cacheKey, have }  (один раз на соединение)
```

Рукопожатие и пропуск пересылки (игра):

```
CompanionRuntime.Receive(assets_hello)
  └─ EnsureAssetConnectionStateLocked  (сброс при смене ConnectionEpoch)
       └─ _pageCacheKey / _pageHave / _assetsHelloReceived
CompanionPlugin.OnStats (каждый тик)
  ├─ ShouldSendAssets("map"|"journal"|"cards")
  │    ├─ hello получен: ключ совпал и группа в have → false (не извлекать и не слать)
  │    └─ hello нет: grace 1500 мс → false до истечения, затем true
  ├─ DreadDelusionV1Reader.ReadMap/ReadJournal/ReadCards(includeAssets)
  │    └─ includeAssets=false → TryRead не вызывается (динамика читается)
  └─ CompanionRuntime.PublishMap/PublishJournal/PublishCards
       └─ повторная проверка ShouldSendAssets (идемпотентно) → StateSerializer(*_assets, cacheKey)
```

Сохранение (страница):

```
DDStore.onAssets → app.js (дебаунс ~750 мс, принудительный flush на pagehide)
  └─ DDAssetCache.save(cacheKey, groups)
       └─ put в "current": ключ совпал → мерж групп; другой ключ → старые группы отброшены
```

**Инвариант кэша:** в сторе `assets` всегда **ровно одна** запись с ключом `"current"` формата
`{ key, groups, savedAt }`. Запись только перезаписывается (`put`), никогда не добавляется; при смене
ключа старые группы выбрасываются, а посторонние записи удаляются на `load()`. Поэтому хранилище не
растёт ни при перезагрузках, ни при обновлении компаньона. Подробнее о контракте: [`protocol.md`](protocol.md);
о бюджете: [`performance.md`](performance.md).

## Модель потоков

| Поток | Что делает |
|---|---|
| Unity main thread | Harmony-хуки: чтение состояния, выполнение команд |
| Фоновые задачи `TcpLineClient` | Соединение; отдельная задача читает входящие строки, отдельная — отправляет снимки и результаты по сигналу |
| WebView main thread | Разбор сообщений, отрисовка DOM |

Обмен между потоками — через потокобезопасные структуры: `ConcurrentQueue` для команд и
`lock` для последнего снимка. Unity-объекты читаются **только** в главном потоке.

## Жизненный цикл

1. **Загрузка.** BepInEx вызывает `CompanionPlugin.Load`. Плагин читает `DROIDDECK_COMPANION_TOKEN`
   и `DROIDDECK_COMPANION_PORT`, создаёт транспорт и runtime, ставит Harmony-патчи.
2. **Подключение.** `TcpLineClient` подключается к `127.0.0.1:20001`, отправляет токен первой
   строкой, затем — последний снимок.
3. **Работа.** `SlowUpdate` читает состояние на каждом тике; при изменении снимок публикуется сразу.
   При каждом `Update` обрабатывается не более одной команды.
4. **Разрыв.** При потере соединения транспорт переподключается с экспоненциальной задержкой
   (250 мс → 5 с) и повторяет последний снимок.
5. **Выгрузка.** `CompanionPlugin.Unload` останавливает транспорт и очищает кеш иконок.

## Обработка ошибок

- Ошибка чтения состояния → публикуется `ResourceSnapshot.Unavailable`, кеш иконок очищается,
  ошибка логируется один раз.
- Ошибка выполнения команды → возвращается `command_result` с `ok: false`.
- Неверное входящее сообщение → игнорируется (не роняет игру).
- Ошибка сети → переподключение с backoff.

## Связанные документы

- Формат сообщений: [`protocol.md`](protocol.md)
- Работа с игрой: [`game-adapter.md`](game-adapter.md)
- Карта: [`map.md`](map.md)
- Производительность: [`performance.md`](performance.md)
