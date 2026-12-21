# Dread Delusion Companion

Компаньон для [DroidDeck](https://github.com/Droid-Deck/DroidDeck): выводит журнал **Dread
Delusion** на нижний экран устройства — карточки предметов и заклинаний и карту мира — и
позволяет выбирать и использовать предметы касанием.

Пакет состоит из двух частей:

- **игровой плагин** (C#/.NET 6, BepInEx 6 IL2CPP + Harmony) — читает состояние игры и выполняет
  команды в главном потоке Unity;
- **страница** (vanilla JS в WebView DroidDeck) — рисует карточки предметов и заклинаний и карту,
  отправляет команды.

Обе части общаются по локальному TCP-соединению строками JSON.

![Страница компаньона на нижнем экране](../shots/companion-final.png)

## Возможности

- **Шесть быстрых ячеек предметов**: название, редкость, количество и **иконка** (извлекается из
  Unity-спрайта и передаётся как PNG data URL); активная ячейка подсвечивается.
- **Шесть ячеек заклинаний**: ячейки выше навыка «Колдовство» заблокированы (крестик), пустые
  показывают плейсхолдер, занятые — иконку заклинания; активная ячейка подсвечивается.
- **Карта**: отдельная вкладка с игровой картой — открытые области, их взаимное расположение,
  метки локаций и позиция игрока; области открываются постепенно, как в игре.
- **Использование предмета касанием (два шага)**: первый тап по карточке отправляет `quick_select`
  (ячейка становится текущей), второй тап по активной карточке — `quick_use`; плагин проверяет
  состояние и вызывает игровое действие в главном потоке.
- **Выбор заклинания касанием (один шаг)**: тап по карточке заклинания отправляет `spell_select`
  (ячейка становится текущей быстрой ячейкой заклинаний).
- **Шрифт игры**: страница читает UI-шрифт (Alagard LT) из файлов игры в рантайме и кеширует его.
- **Обратная связь по команде**: результат (`ok`/`rejected`) возвращается на страницу.
- **Автопереподключение**: при разрыве соединение восстанавливается, последний снимок повторяется.
- **Токен-аутентификация**: первая строка соединения — секрет из окружения.
- **Устойчивость к сбоям**: неверные сообщения игнорируются, ошибки чтения не роняют игру.

## Технологии

| Слой | Технология |
|---|---|
| Игровой плагин | C# / .NET 6 (`net6.0`), BepInEx 6 IL2CPP, HarmonyLib, Il2CppInterop |
| Игра | Unity IL2CPP (Dread Delusion), запуск через Wine/Box64 в DroidDeck |
| Транспорт | TCP `127.0.0.1:20001`, построчный фрейминг (LF), UTF-8 |
| Протокол | JSON (`System.Text.Json`), версия `v: 1` |
| Иконки | извлечение пикселей из Unity-текстуры, PNG (zlib), Base64 data URL |
| Страница | vanilla JS (без фреймворков), WebView Chromium 109 |
| API страницы | `window.droiddeck` (DroidDeck companion API) |
| Тесты | консольные .NET-проекты + Node.js-скрипт |

## Архитектура

```
┌──────────────────────────── DroidDeck (Android) ────────────────────────────┐
│  CompanionWebPage (WebView)                                                 │
│    page/  protocol.js · state-store.js · resource-view.js · map-view.js ·   │
│           bridge-client.js                                                  │
│         ▲ window.droiddeck.onMessage            window.droiddeck.send ▼     │
│  CompanionBridge (TCP-сервер 127.0.0.1:20001, lines, token)                 │
└───────────────────────────────────┬─────────────────────────────────────────┘
                                    │ TCP, UTF-8, один JSON на строку
┌───────────────────────────────────┴─────────────────────────────────────────┐
│  Dread Delusion (Unity IL2CPP, Wine/Box64)                                  │
│    BepInEx 6 + Harmony                                                      │
│      CompanionPlugin ── Harmony postfix ── DelusionStats.SlowUpdate         │
│                      └─ Harmony postfix ── DelusionPlayerActions.Update     │
│      CompanionRuntime ── TcpLineClient ── StateSerializer                   │
│      DreadDelusionV1Reader ── QuickSlotSpriteProvider ── PngEncoder         │
│                            └─ MapSpriteProvider ── MapLayout                │
└─────────────────────────────────────────────────────────────────────────────┘
```

Подробнее: [`docs/architecture.md`](docs/architecture.md).

## Быстрый старт

### Сборка плагина

```sh
dotnet build companion/src/DreadDelusionCompanion.csproj -c Release
```

Результат: `companion/src/bin/Release/DreadDelusionCompanion.dll`. Скопируйте его в пакет:

```sh
cp companion/src/bin/Release/DreadDelusionCompanion.dll \
   companion/packages/dreaddelusion/game/BepInEx/plugins/DreadDelusionCompanion/
```

### Установка на устройство

Через `droiddeckctl` (нужен активный lease и включённый тумблер `Setup > Developer > droiddeckctl`):

```sh
tools/game-control/lease.sh acquire "companion install"
tools/game-control/ddctl.sh companion push companion/packages/dreaddelusion --app 1574240
tools/game-control/lease.sh release
```

Пакет сам копирует `game/`-файлы в папку игры по правилам `install.files` из
[`companion.json`](packages/dreaddelusion/companion.json:1) и **сам ставит BepInEx 6 IL2CPP
be.794**: `install.downloads` скачивает официальный архив, проверяет `sha256` и распаковывает
его в `windows_content`. Если BepInEx 6 IL2CPP уже установлен, скачивание пропускается
(`ifMissing`). Вручную ставить BepInEx не нужно.

### Запуск и проверка

```sh
tools/game-control/launch.sh          # запустить игру и дождаться фокуса
tools/game-control/run-save.sh        # пропустить интро и загрузить Save1
```

Плагин загружается автоматически. Проверка в `BepInEx/LogOutput.log`:

```
[Info : BepInEx] Loading [Dread Delusion Companion 0.5.0]
[Info :Dread Delusion Companion] Resource adapter installed; waiting for a loaded region.
```

## Протокол (кратко)

Одно сообщение — одна строка JSON. Первая строка соединения — токен.

**Игра → страница** — снимок состояния:

```json
{"v":1,"type":"dd_state","seq":42,"play":true,
 "quickSlots":{"available":true,"activeIndex":2,"version":7,"reason":null,
   "slots":[{"instanceId":"…","itemId":"throwableKnife","name":"Метательный нож","rarity":"Poor","amount":67,"stackable":true,"icon":"data:image/png;base64,…"},null,null,null,null,null]},
 "spellSlots":{"available":true,"activeIndex":1,"availableCount":4,"version":3,"reason":null,
   "slots":[null,{"instanceId":"…","itemId":"spellHome","name":"Возвращение Домой","rarity":"Poor","amount":1,"stackable":false,"icon":"data:image/png;base64,…"},null,null,null,null]}}
```

**Страница → игра** — команда быстрой ячейки (`quick_select` — сделать ячейку активной,
`quick_use` — использовать предмет):

```json
{"v":1,"type":"command","command":"quick_use","requestId":"…","index":2,
 "itemId":"throwableKnife","instanceId":"…","stateVersion":7,"expiresAtMs":1797753000000}
```

**Игра → страница** — результат команды:

```json
{"v":1,"type":"command_result","requestId":"…","ok":true,"reason":null}
```

**Игра → страница** — карта (раскладка один раз, спрайты по одному на регион, состояние при
изменении):

```json
{"v":1,"type":"map_assets","width":4500,"height":4500,"regions":[{"id":"hallowMid","x":1732.5,"y":1795.5,"w":975,"h":975,"rotation":0,"scaleX":1,"scaleY":1}]}
{"v":1,"type":"map_asset","id":"hallowMid","icon":"data:image/png;base64,…"}
{"v":1,"type":"map_state","open":["hallowMid","hallowEast"],"player":{"south":0.5618,"west":0.5012},"hasCompass":1}
```

Полное описание: [`docs/protocol.md`](docs/protocol.md), карта — [`docs/map.md`](docs/map.md).

## Производительность

Компаньон спроектирован так, чтобы не влиять на частоту кадров игры:

- **кеш иконок** — PNG-кодирование выполняется один раз на предмет и переиспользуется
  (LRU, ключ по идентичности спрайта/текстуры и её `updateCount`);
- **структурное сравнение** — снимок публикуется только при реальном изменении состояния;
- **частота обновления** — снимок уходит только при изменении, сразу (latest-wins, без окна
  частоты); чтение на каждом игровом тике дешёвое, потому что иконки закешированы;
- **событийный транспорт** — в покое поток не опрашивает сокет каждые 16 мс, а спит до появления
  данных;
- **плавная отрисовка** — страница интерполирует ширину полоски ресурсов по кадрам, повторяя
  поведение игрового UI, поэтому полоска движется плавно даже при дискретных снимках;
- **инкрементальная отрисовка** — при изменении только ресурсов быстрые ячейки не пересоздаются.

Измеренный темп кадров с включённым компаньоном: **0.5–0.7 % кадров вне ритма** (окно 30 с).

> **Важно.** Диагностический плагин `dd-diag` (из `tools/diag-plugin/`) при загрузке даёт
> заметные статтеры (1.6–3.6 % кадров вне ритма, всплески 50/66 мс). Держите его **выключенным**
> во время обычной игры. Подробности и замеры: [`docs/performance.md`](docs/performance.md).

## Тесты

```sh
dotnet run --project companion/tests/TransportTests.csproj -c Release   # транспорт, протокол, сравнение
dotnet run --project companion/tests/SpriteCacheTests.csproj -c Release # кеш иконок
node companion/packages/dreaddelusion/preview/test-page.cjs             # страница
node companion/packages/dreaddelusion/preview/test-font.cjs             # шрифт игры (IndexedDB-кеш)
```

## Документация

| Документ | Содержание |
|---|---|
| [`docs/architecture.md`](docs/architecture.md) | Компоненты, поток данных, жизненный цикл |
| [`docs/protocol.md`](docs/protocol.md) | Формат сообщений, поля, валидация, версии |
| [`docs/game-adapter.md`](docs/game-adapter.md) | Harmony-хуки, чтение состояния, выполнение команд |
| [`docs/map.md`](docs/map.md) | Карта: структура в игре, извлечение спрайтов, протокол, отрисовка |
| [`docs/performance.md`](docs/performance.md) | Оптимизации, замеры, `dd-diag` |
| [`docs/development.md`](docs/development.md) | Сборка, тесты, установка, отладка |

## Структура репозитория

```
companion/
  src/                         # игровой плагин (C#)
    CompanionPlugin.cs         # точка входа BepInEx, Harmony-патчи
    application/               # CompanionRuntime: очередь команд, публикация
    domain/                    # модели состояния и сравнение
    game-adapter/              # чтение игры, иконки, PNG
    protocol/                  # сериализация и разбор команд
    transport/                 # TCP-клиент
  packages/dreaddelusion/      # пакет компаньона
    companion.json             # манифест
    page/                      # страница (JS)
    game/                      # файлы для установки в игру (DLL)
    preview/                   # офлайн-тесты страницы
  tests/                       # консольные тесты
  docs/                        # документация
```

## Ограничения

- При первом запуске после установки BepInEx генерирует interop-сборки, поэтому запуск может
  занять больше времени; если плагин не появился в логе, запустите игру ещё раз.
- Установка пакета требует интернет: BepInEx скачивается с `builds.bepinex.dev` и проверяется по
  `sha256`; после установки игра работает офлайн.
- Отключение пакета удаляет файлы BepInEx, которые он установил, но сгенерированные при запуске
  `BepInEx/interop`, `BepInEx/config` и логи остаются; для полной очистки удалите папку `BepInEx`.
- Компаньон рассчитан на **Dread Delusion** (Steam appid `1574240`) и конкретные игровые типы
  (`DelusionStats`, `DelusionEquipment`, `DelusionPlayerActions`). Для другой игры нужен свой
  адаптер.
- Команда `quick_use` использует **текущий** активный слот: если запрошенный предмет не активен,
  плагин переключает слот через `DelusionEquipment.SwitchItem` и проверяет результат. Команда
  `quick_select` делает ячейку текущей без использования предмета (первый тап по карточке).
- Иконки ограничены размером 128×128 пикселей; более крупные спрайты не передаются.
- Спрайты карты крупнее лимита строки транспорта даунскейлятся; карта показывает открытые регионы,
  метки локаций и позицию игрока.
- WebView — Chromium 109: новые веб-API недоступны.
