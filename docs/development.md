# Разработка

## Предусловия

- **.NET SDK** (для сборки плагина и тестов; целевой фреймворк плагина — `net6.0`).
- **Node.js** (для офлайн-теста страницы).
- **Python 3** и **adb** (для `droiddeckctl` и управления устройством).
- Ссылки на игровые сборки в `staging/` (BepInEx, interop-сборки) — предоставляются родительским
  рабочим пространством, см. [`src/DreadDelusionCompanion.csproj`](../src/DreadDelusionCompanion.csproj:7).

## Сборка

```sh
dotnet build companion/src/DreadDelusionCompanion.csproj -c Release
```

Результат: `companion/src/bin/Release/DreadDelusionCompanion.dll`.

Скопируйте DLL в пакет перед установкой:

```sh
cp companion/src/bin/Release/DreadDelusionCompanion.dll \
   companion/packages/dreaddelusion/game/BepInEx/plugins/DreadDelusionCompanion/
```

## Тесты

| Тест | Команда | Что проверяет |
|---|---|---|
| Транспорт и протокол | `dotnet run --project companion/tests/TransportTests.csproj -c Release` | Токен, UTF-8, снимок, переподключение, фрагментированный ввод, неблокирующая публикация, разбор команд, дедупликация, структурное сравнение |
| Кеш иконок | `dotnet run --project companion/tests/SpriteCacheTests.csproj -c Release` | Идентичность спрайта, изменения текстуры/прямоугольника, повтор после ошибки, очистка, ограничение кеша |
| Карта | `dotnet run --project companion/tests/MapTests.csproj -c Release` | Раскладка, ресемплер, ограничение размера, сравнение, сериализация, провайдер |
| Кеш карты | `dotnet run --project companion/tests/ReaderTests.csproj -c Release` | Кеш спрайтов карты переживает незагруженный регион; смена контекста его сбрасывает; `includeAssets:false` не извлекает спрайты, но читает динамику |
| Журнал | `dotnet run --project companion/tests/JournalTests.csproj -c Release` | Извлечение рамки и иконок вкладок, кеш, сериализация `journal_assets`/`journal_asset` |
| Переподключение карты и журнала | `dotnet run --project companion/tests/RuntimeTests.csproj -c Release` | `map_assets`/`map_state` и `journal_assets`/`journal_asset` отправляются один раз и переотправляются после переподключения; разбор `assets_hello`, `AssetCache.Key`, `cacheKey` в сериализаторах |
| Рукопожатие ассетов | `dotnet run --project companion/tests/AssetHandshakeTests.csproj -c Release` | На реальном сокете: совпадение/несовпадение ключа, частичный `have`, grace 0 и 300 мс, reconnect |
| Страница | `node companion/packages/dreaddelusion/preview/test-page.cjs` | Разбор протокола, store, отрисовка DOM, инкрементальное обновление, иконки, карта |
| Шрифт игры | `node companion/packages/dreaddelusion/preview/test-font.cjs` | Чтение UI-шрифта из файлов игры, применение через FontFace, кеш в IndexedDB и фолбэки |
| Кэш ассетов (страница) | `node companion/packages/dreaddelusion/preview/test-asset-cache.cjs` | 10 сценариев кэша: единственная запись, отсутствие роста при смене ключа, уборка мусора, quota, лимит 20 МиБ, отсутствие IndexedDB |
| Гидратация и рукопожатие (страница) | `node companion/packages/dreaddelusion/preview/test-asset-hydrate.cjs` | hydrate/store/cacheKey/bridge/app-init: ровно один `assets_hello` на соединение, дебаунс, `pagehide` |

Тестовые проекты используют общие исходники через `Compile Include` и изолируют артефакты через
[`tests/Directory.Build.props`](../tests/Directory.Build.props:1).

## Структура пакета

```
packages/dreaddelusion/
  companion.json               # манифест: id, версия, link, install, permissions
  page/                        # страница (index.html, *.js, style.css)
  game/BepInEx/plugins/DreadDelusionCompanion/DreadDelusionCompanion.dll
  preview/                     # sample.txt и офлайн-тест страницы
```

Манифест [`companion.json`](../packages/dreaddelusion/companion.json:1) описывает:

- `link` — TCP-порт, фрейминг, токен;
- `install.files` — что копировать в папку игры;
- `install.downloads` — BepInEx 6 IL2CPP be.794: официальный архив, `sha256`, распаковка в
  `windows_content`, `ifMissing` — не скачивать, если BepInEx уже установлен;
- `install.env` — `WINEDLLOVERRIDES=winhttp=n,b`;
- `permissions` — `commands` (страница может слать команды).

## Установка на устройство

```sh
tools/game-control/lease.sh acquire "companion install"
tools/game-control/ddctl.sh companion push companion/packages/dreaddelusion --app 1574240
tools/game-control/ddctl.sh companion list
tools/game-control/lease.sh release
```

BepInEx ставится автоматически при включении пакета: `install.downloads` скачивает архив
be.794, проверяет `sha256` и распаковывает его в `windows_content`. Отдельный
`tools/deploy_bepinex.sh` для этого пакета не нужен. На время установки нужен интернет;
после установки игра работает офлайн.

Проверка установленной DLL:

```sh
tools/game-control/ddctl.sh guest -- sh -c \
  'sha256sum "/root/.local/share/Steam/steamapps/common/Dread Delusion/windows_content/BepInEx/plugins/DreadDelusionCompanion/DreadDelusionCompanion.dll"'
```

## Управление устройством

Инструменты в [`tools/game-control/`](../../tools/game-control/README.md:1):

| Скрипт | Назначение |
|---|---|
| `lease.sh` | `acquire` / `status` / `release` / `clear-stale` |
| `ddctl.sh` | обёртка над `droiddeckctl` (подхватывает lease) |
| `launch.sh` | запуск игры и ожидание фокуса |
| `run-save.sh` | пропуск интро и загрузка Save1 |

Полезные команды:

```sh
tools/game-control/ddctl.sh state                 # фаза, фокус, лог-каталог
tools/game-control/ddctl.sh pacing                # темп кадров
tools/game-control/ddctl.sh screenshot shots/x.png --display bottom
tools/game-control/ddctl.sh input pad a           # ввод в игру
tools/game-control/ddctl.sh quit 1574240          # закрыть игру
```

## Отладка

- **Лог плагина**: `BepInEx/LogOutput.log` рядом с exe игры. Читать через
  `ddctl.sh guest -- sh -c 'tail -n 40 "…/BepInEx/LogOutput.log"'`.
- **Лог игры**: `…/compatdata/1574240/pfx/drive_user/AppData/LocalLow/Lovely Hell Place/Dread Delusion/Player.log`.
- **Страница**: `chrome://inspect` при включённой отладке; консоль WebView пишется в лог DroidDeck.
- **Офлайн-проверка страницы**: `node companion/packages/dreaddelusion/preview/test-page.cjs`.

> **Не оставляйте `dd-diag` включённым** во время обычной игры — он даёт статтеры. См.
> [`performance.md`](performance.md).

## Расширение

### Добавить поле в снимок

1. Добавьте поле в модель ([`ResourceSnapshot`](../src/domain/ResourceSnapshot.cs:1) или
   [`QuickSlotSnapshot`](../src/domain/QuickSlotSnapshot.cs:1)).
2. Заполните его в [`DreadDelusionV1Reader.Read`](../src/game-adapter/DreadDelusionV1Reader.cs:34).
3. Добавьте сериализацию в [`StateSerializer`](../src/protocol/StateSerializer.cs:9).
4. Учтите поле в [`ResourceSnapshotComparer`](../src/domain/ResourceSnapshotComparer.cs:3), если оно
   должно влиять на публикацию.
5. Добавьте разбор и валидацию в [`protocol.js`](../packages/dreaddelusion/page/protocol.js:3) и
   отрисовку в [`resource-view.js`](../packages/dreaddelusion/page/resource-view.js:11).
6. Обновите тесты и [`preview/sample.txt`](../packages/dreaddelusion/preview/sample.txt:1).

### Добавить команду

1. Расширьте [`UseCommand`](../src/protocol/UseCommand.cs:5) и его `TryParse`.
2. Реализуйте выполнение в [`DreadDelusionV1Reader`](../src/game-adapter/DreadDelusionV1Reader.cs:1).
3. Отправьте команду со страницы в [`app.js`](../packages/dreaddelusion/page/app.js:3).
4. Добавьте тесты разбора и дедупликации.

### Обновление ассетов/кэша

Статические ассеты (карта, журнал, карточки) кэшируются на странице в IndexedDB под ключом игры
`AssetCache.Generation + ":" + PluginVersion` (см. [`AssetCache`](../src/protocol/AssetCache.cs:12)).

- **Бампайте `AssetCache.Generation`** (`dd-assets-1`), когда меняется логика извлечения или набор
  ассетов: старый кэш страницы станет недействительным и ассеты перешлются заново.
- **Версия плагина участвует в ключе** ([`CompanionPlugin.PluginVersion`](../src/CompanionPlugin.cs:23)),
  поэтому обновление компаньона само инвалидирует кэш — отдельный бамп `Generation` для этого не нужен.
- **Правило:** кэш хранит **ровно одну** запись `current` и только перезаписывается. Нельзя вводить
  записи на версию/ключ/группу или «снимки» — это нарушит инвариант «хранилище не растёт».

Посмотреть/очистить кэш вручную: DevTools → **Application** → **IndexedDB** → `dd-companion-assets`
→ `assets` → запись `current` (удалить её — то же, что очистить кэш).

## Соглашения

- Одно решение — в одном месте; минимальная правка, решающая задачу.
- Данные проверяются на границе (разбор входящих сообщений), внутри — доверяем.
- Unity-объекты читаются только в главном потоке.
- Изменения сопровождаются тестом, который вызывает код так, как это делает пользователь.
