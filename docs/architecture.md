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
| `PngEncoder` | [`src/game-adapter/PngEncoder.cs`](../src/game-adapter/PngEncoder.cs:1) | Кодирование RGBA в PNG data URL |
| `TcpLineClient` | [`src/transport/TcpLineClient.cs`](../src/transport/TcpLineClient.cs:1) | TCP-клиент, построчный фрейминг, переподключение |
| `StateSerializer` | [`src/protocol/StateSerializer.cs`](../src/protocol/StateSerializer.cs:1) | Сериализация снимка в JSON |
| `UseCommand` / `CommandDeduplicator` | [`src/protocol/UseCommand.cs`](../src/protocol/UseCommand.cs:1) | Разбор команд и защита от повторов |
| `ResourceSnapshot` / `QuickSlotSnapshot` | [`src/domain/`](../src/domain/) | Модели состояния |
| `ResourceSnapshotComparer` | [`src/domain/ResourceSnapshotComparer.cs`](../src/domain/ResourceSnapshotComparer.cs:1) | Структурное сравнение снимков |

### Страница (`packages/dreaddelusion/page/`)

| Компонент | Файл | Ответственность |
|---|---|---|
| `DDProtocol` | [`page/protocol.js`](../packages/dreaddelusion/page/protocol.js:1) | Разбор и валидация входящих сообщений |
| `DDStore` | [`page/state-store.js`](../packages/dreaddelusion/page/state-store.js:1) | Состояние страницы, порядок `seq`, статусы |
| `DDView` | [`page/resource-view.js`](../packages/dreaddelusion/page/resource-view.js:1) | Отрисовка ресурсов и ячеек |
| `DDBridge` | [`page/bridge-client.js`](../packages/dreaddelusion/page/bridge-client.js:1) | Подключение к `window.droiddeck` |
| `app.js` | [`page/app.js`](../packages/dreaddelusion/page/app.js:1) | Связывание: создание store, отправка `quick_use` |

## Поток данных

### Публикация состояния (игра → страница)

```
DelusionStats.SlowUpdate (Unity main thread)
  └─ Harmony postfix → CompanionPlugin.OnStats
       ├─ троттлинг чтения: не чаще 30 Гц (dirty → сразу)
       └─ DreadDelusionV1Reader.Read
            ├─ characterStats → health / magic / stamina
            └─ DelusionEquipment.eqpUseables → 6 ячеек
                 └─ QuickSlotSpriteProvider.TryGetDataUrl (кеш)
       └─ CompanionRuntime.Publish
            ├─ ResourceSnapshotComparer.StructuralEquals  (нет изменений → выход)
            ├─ стабилизация версии ячеек
            └─ StateSerializer.Serialize → TcpLineClient.Publish (latest-wins, ≤ 30 Гц)
```

`TcpLineClient` держит только **последний** снимок и отправляет его в фоновом потоке. Промежуточные
снимки не накапливаются. Чтение ограничено 30 Гц (после команды — сразу), а отправка снимка — не
чаще 30 Гц: изменения внутри окна схлопываются в последний (latest-wins).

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
3. **Работа.** `SlowUpdate` читает состояние не чаще 30 Гц (после команды — сразу); при изменении
   снимок публикуется, но не чаще 30 Гц. При каждом `Update` обрабатывается не более одной команды.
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
- Производительность: [`performance.md`](performance.md)
