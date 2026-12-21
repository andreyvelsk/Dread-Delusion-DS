# Карта

Компаньон показывает игровую карту Dread Delusion на отдельной вкладке нижнего экрана: открытые
области, их взаимное расположение и позицию игрока. Карта соответствует игровой — области
открываются постепенно, и как только карта обновляется в игре, обновляется и компаньон.

Подход — **рантайм-извлечение спрайтов** (как для иконок предметов): плагин читает `Image`-спрайты
регионов карты и их `RectTransform`-раскладку, шлёт их на страницу, а страница собирает карту из
них на canvas.

## Структура карты в игре

Карта — это композит UI-спрайтов, а не одна текстура. Источник данных — `MapUserInterface`,
доступный через `DelusionBooks.instance.mapUI` (не `null` и при закрытом журнале).

| Сущность | Смысл |
|---|---|
| `mapFullTransform` (`Map_Full`) | Контейнер карты, `sizeDelta = (4500, 4500)` |
| 17 регионов-`GameObject` | `hallowMid/West/East/South`, `endlessNorth/Mid/South`, `clockworkNorth/Mid/South`, `endgameNE/NW/SE/SW`, `pwyllNorth/East/West` |
| `Image` региона | Спрайт региона (`sprite`/`texture`/`textureRect`) |
| `activeSelf` региона | Открыт ли регион (виден на карте) |
| `landmarkParent` (`LandmarksParent`) | Контейнер меток локаций (47 детей: 31 «map landmark» + 16 «region landmark») |
| `Image` метки | Спрайт метки (`sprite`/`texture`/`textureRect`, текстура 150×150) |
| `MapLandmark.mouseOverTooltip.titleKey` | Стабильный ID метки (например `LMRK_BELLTOWER`) |
| `activeSelf` метки | Открыта ли метка (видна на карте) |
| `hasCompass` | Есть ли компас (0/1) |
| `GetPlayerMapPos.southPercentage` / `westPercentage` | Позиция игрока в долях 0–1 |

Особенности, установленные probe-сборкой (см. [`MAP-PROBE-REPORT.md`](../../docs/map/MAP-PROBE-REPORT.md:1)):

- **Отдельные текстуры на регион** (не общий атлас): 650×650, 900×900 или 1500×1500. Спрайт —
  под-прямоугольник `textureRect` внутри своей текстуры.
- `packed = false`, `packingRotation = None` — **поворотов и упакованных атласов нет**.
- `RectTransform` региона: `anchorMin = anchorMax = (0,1)`, `pivot = (0.5,0.5)`, `eulerZ = 0`,
  `localScale = (1,1,1)`, `sizeDelta = размер текстуры × 1.5` (975 / 1350 / 2250).
- **Источник состояния открытия — `activeSelf` регионов-`GameObject`.** `MapUserInterface.areaList`
  и `DelusionRegions.GetCurrentlyActiveMasterRegions()` на проверенном сохранении пусты и состояние
  не отражают.
- `activeSelf` заполняется игрой в `MapUserInterface.OnEnable → RefreshData()` при **открытии**
  карты; до первого открытия все регионы неактивны. Компаньон вызывает `RefreshData()` сам (один
  раз на контекст после загрузки сохранения), поэтому карта видна до открытия игровой карты.
- Регионы — дети промежуточных контейнеров (например `Hallow_MapItems`), а не `Map_Full`
  напрямую, поэтому центр региона берётся в локальном пространстве контейнера
  (`container.InverseTransformPoint`), а не из `anchoredPosition` региона.
- `hasCompass` и `GetPlayerMapPos` валидны **только после первого открытия карты за сессию**; до
  этого они равны `0`.

## Метки локаций

Помимо регионов и маркера игрока, компаньон показывает **метки открытых локаций** (святыня,
разбойничья башня, палатка картографа и т.п.): спрайт метки, название и координаты. Масштаб и
расположение повторяют нативную игровую карту; метка может находиться в области, где тайл карты
ещё не открыт (в «пустом» месте). Показываются **только открытые** метки (из `map.openLandmarks`);
нераскрытые метки, чья раскладка и спрайт всё равно передаются, остаются скрытыми. По тапу на метку
её спрайт слегка увеличивается (с анимацией) и рядом появляется подпись с названием.

Особенности, установленные probe-сборкой (см.
[`MAP-LANDMARKS-PROBE-REPORT.md`](../../docs/map/MAP-LANDMARKS-PROBE-REPORT.md:1)):

- **Источник списка — дети `MapUserInterface.landmarkParent`** (`LandmarksParent`, 47 шт. = 31
  «map landmark» + 16 «region landmark»). Массив `landmarks` (`Image[]`, 32) — подмножество с
  дубликатом `Landmark_Emberian`; `landmarkList`/`areaList`/`ReturnHallowMapList()` пусты.
- **ID метки** — `MapLandmark.mouseOverTooltip.titleKey` (стабильный ключ, например
  `LMRK_BELLTOWER`, всегда доступен).
- **Название** — `DelusionTextFiles.instance.GetText(titleKey)` (менеджер локализации). Работает
  для **всех** меток (активных и неактивных) **до открытия карты**. Fallback — статическая таблица
  `titleKey → название` на 47 записей (другая локализация/версия игры).
- **Состояние открытия** — `activeSelf` метки-`GameObject` (как у регионов); читается и при
  закрытой карте после первого открытия.
- **Раскладка** — прямые дети `LandmarksParent` внутри `Map_Full`; `anchorMin = anchorMax = (0,1)`,
  `pivot = (0.5,0.5)`, `localScale = (1,1,1)`, `eulerZ = 0`. Центр берётся в локальном пространстве
  контейнера (`container.InverseTransformPoint`), как у регионов.
- **Спрайт** — `Image.sprite` + `texture` 150×150 + `textureRect`; `packed = false`, поворота нет.
- **`RegionMapLandmark`** на UI-метках отсутствует (`mapLandmarkTag`/`isLandmark` недоступны).

## Backend (плагин)

### Извлечение спрайтов и раскладки

[`MapSpriteProvider`](../src/game-adapter/MapSpriteProvider.cs:17) — аналог
[`QuickSlotSpriteProvider`](../src/game-adapter/QuickSlotSpriteProvider.cs:6) для карты:

1. [`TryRead`](../src/game-adapter/MapSpriteProvider.cs:47) возвращает `MapSnapshot` с закешированными
   ассетами и текущим состоянием открытия.
2. [`TryGetAssets`](../src/game-adapter/MapSpriteProvider.cs:54) при первом доступе (или смене
   игрового контекста) обходит 17 регионов, для каждого находит `Image`, извлекает пиксели и
   считает раскладку. Результат кешируется по `contextId`.
3. [`TryReadRegion`](../src/game-adapter/MapSpriteProvider.cs:93) берёт `sprite`, читает пиксели
   через [`SpritePixelReader`](../src/game-adapter/SpritePixelReader.cs:11), кодирует PNG и считает
   прямоугольник через [`MapLayout.Compute`](../src/game-adapter/MapLayout.cs:18).
4. [`ReadOpen`](../src/game-adapter/MapSpriteProvider.cs:78) на каждом тике читает `activeSelf`
   каждого региона — это дешёвая операция.

Извлечение пикселей общее с иконками предметов: [`SpritePixelReader.TryRead`](../src/game-adapter/SpritePixelReader.cs:13)
копирует текстуру в `RenderTexture`, читает `textureRect` и возвращает RGBA сверху вниз. В отличие
от иконок, **лимита 128×128 нет**.

### Извлечение меток локаций

[`MapLandmarkProvider`](../src/game-adapter/MapLandmarkProvider.cs:26) — аналог `MapSpriteProvider`
для меток:

1. [`TryRead`](../src/game-adapter/MapLandmarkProvider.cs:97) при первом доступе (или смене
   контекста) обходит детей `landmarkParent`, для каждой метки читает спрайт через
   [`SpritePixelReader`](../src/game-adapter/SpritePixelReader.cs:13), считает прямоугольник через
   [`MapLayout.Compute`](../src/game-adapter/MapLayout.cs:18), читает ID и название. Результат
   кешируется по `contextId`; дубликаты по `Id` отбрасываются.
2. ID — `MapLandmark.mouseOverTooltip.titleKey`; название —
   `DelusionTextFiles.instance.GetText(titleKey)` с fallback-таблицей на 47 записей.
3. [`ReadOpen`](../src/game-adapter/MapLandmarkProvider.cs:104) на каждом тике читает `activeSelf`
   каждой метки — дешёвая операция.
4. Спрайт кодируется через [`MapSpriteProvider.EncodeBounded`](../src/game-adapter/MapSpriteProvider.cs:144)
   (тот же лимит 900 000 символов Base64, даунскейл при превышении).

### Раскладка

[`MapLayout.Compute`](../src/game-adapter/MapLayout.cs:18) переводит центр региона (в локальном
пространстве контейнера, Unity y-вверх) в прямоугольник с началом в **левом верхнем углу** (x
вправо, y вниз):

```
x = centerX + width/2  - w/2
y = height/2 - centerY - h/2
```

Такая система совпадает с системой canvas на странице.

Экранный прямоугольник спрайта считается как `textureRect.size × sizeDelta / textureSize` со сдвигом
на `textureRect` внутри текстуры (слот `sizeDelta` равен `textureSize × 1.5`): игра отображает всю
текстуру региона на слот, поэтому спрайт стоит на своём месте внутри текстуры, а не по центру слота.
Именно это даёт единый масштаб всех регионов и совпадение дорог/реки на стыках.

### Доменная модель

[`MapSnapshot`](../src/domain/MapSnapshot.cs:56) объединяет статическую и динамическую части:

- статика — `Width`/`Height` контейнера, список [`MapRegionAsset`](../src/domain/MapSnapshot.cs:20)
  (id, PNG data URL, прямоугольник, поворот, масштаб) и список
  [`MapLandmarkAsset`](../src/domain/MapSnapshot.cs:38) (id, локализованное имя, PNG data URL,
  прямоугольник, поворот, масштаб);
- динамика — `Open` (id открытых регионов), `OpenLandmarks` (id открытых меток), `South`/`West`
  (позиция игрока), `HasCompass`.

[`MapSnapshotComparer`](../src/domain/MapSnapshotComparer.cs:8) сравнивает части **раздельно**:
[`AssetsEqual`](../src/domain/MapSnapshotComparer.cs:10) — статику (регионы и метки по
record-равенству, включая base64), [`StateEquals`](../src/domain/MapSnapshotComparer.cs:21) —
динамику. Это позволяет слать ассеты один раз, а состояние — только при изменении.

### Чтение состояния

[`DreadDelusionV1Reader.ReadMap`](../src/game-adapter/DreadDelusionV1Reader.cs:108) вызывается из
того же `SlowUpdate`-хука, что и чтение ресурсов:

1. Берёт `DelusionBooks.instance.mapUI`; если `null` — возвращает `null`.
2. **Один раз на контекст** (после загрузки сохранения, `currentMasterRegion != 0`) вызывает
   `MapUserInterface.RefreshData()` — тот же метод, который игра вызывает из `OnEnable` при
   открытии карты. Он активирует `activeSelf` уже открытых регионов, поэтому компаньон показывает
   карту **до** первого открытия игровой карты. Вызов защищён `try/catch` и ограничен тремя
   попытками; если метод недоступен, сохраняется прежнее поведение (регионы появляются после
   открытия карты).
3. Читает закешированные ассеты и состояние открытия регионов через `MapSpriteProvider`.
4. Читает закешированные метки и их состояние открытия через `MapLandmarkProvider` (кеш по
   `contextId`, как у регионов).
5. Находит `GetPlayerMapPos` (`FindObjectOfType`) и читает `southPercentage`/`westPercentage`.
6. Читает `hasCompass`.

Каждое чтение игровых полей — в `try/catch`.

**Важно:** кеш спрайтов карты **не** очищается, когда регион ещё не загружен. Раньше
`Read` при `currentMasterRegion == 0` вызывал `ClearContext()`, который чистил и кеш карты, из-за
чего спрайты переизвлекались на каждом тике до загрузки сохранения. Теперь этот путь вызывает
[`ClearQuickSlots`](../src/game-adapter/DreadDelusionV1Reader.cs:21) (чистит только кеш иконок
ячеек), а кеш карты живёт до реальной смены контекста или явного сброса.

### Публикация и переподключение

[`CompanionRuntime.PublishMap`](../src/application/CompanionRuntime.cs:58) публикует карту:

- **`map_assets`** (раскладка регионов) — один раз, при появлении карты и **повторно после
  переподключения** (сравнивается эпоха соединения `TcpLineClient.ConnectionEpoch`).
- **`map_asset`** (спрайт региона) — по одному сообщению на регион, в том же блоке.
- **`map_landmarks`** (раскладка меток) — один раз, в том же блоке, что и `map_assets`.
- **`map_landmark`** (спрайт метки) — по одному сообщению на метку.
- **`map_state`** (открытие регионов/меток + позиция) — при изменении и **повторно после
  переподключения**, чтобы перезагруженная страница восстановила открытые регионы/метки и позицию,
  а не показывала «Откройте карту в игре».

Сообщения карты идут через очередь транспорта (`Send`), поэтому не вытесняют последний `dd_state`.

## Протокол

Версия протокола остаётся `1`; добавляются три новых `type` (полное описание — в
[`protocol.md`](protocol.md)):

| Сообщение | Когда | Содержимое |
|---|---|---|
| `map_assets` | один раз (+ после переподключения) | `width`, `height`, `regions[]` (раскладка без спрайтов) |
| `map_asset` | один раз на регион | `id`, `icon` (PNG data URL) |
| `map_landmarks` | один раз (+ после переподключения) | `landmarks[]`: `id`, `name`, `x`, `y`, `w`, `h`, `rotation`, `scaleX`, `scaleY` |
| `map_landmark` | один раз на метку | `id`, `icon` (PNG data URL) |
| `map_state` | при изменении (+ после переподключения) | `open[]`, `openLandmarks[]`, `player{south,west}`, `hasCompass` |

Раскладка и спрайты разнесены по разным сообщениям, потому что суммарный payload всех 17 спрайтов
(~4 МБ Base64) превышает лимит строки DroidDeck (1 МиБ).

## Страница

### Парсинг и хранение

[`DDProtocol.parse`](../packages/dreaddelusion/page/protocol.js:68) разбирает и валидирует типы
карты: [`parseMapAssets`](../packages/dreaddelusion/page/protocol.js:12),
[`parseMapAsset`](../packages/dreaddelusion/page/protocol.js:26),
[`parseMapLandmarks`](../packages/dreaddelusion/page/protocol.js:35),
[`parseMapLandmark`](../packages/dreaddelusion/page/protocol.js:49),
[`parseMapState`](../packages/dreaddelusion/page/protocol.js:56). Проверки: `v == 1`; размеры
контейнера > 0; прямоугольники регионов конечны и положительны; `icon` — только
`data:image/png;base64,…` и ≤ 900 000 символов; `open` — массив строк; `player.south/west` — числа
0–1; `hasCompass` — 0/1. Разбор меток **мягкий**: некорректная запись пропускается, а
отсутствующий/пустой `landmarks` трактуется как «меток нет» (совместимость со старым плагином);
`openLandmarks` необязателен, нестроковые элементы отбрасываются.

[`DDStore`](../packages/dreaddelusion/page/state-store.js:3) хранит карту отдельно от снимка
ресурсов: раскладка, спрайты по `id`, открытие и позиция приходят независимыми сообщениями **в
любом порядке** и сливаются в один объект `map`, на который ссылается каждое публикуемое состояние.
Спрайт, пришедший до раскладки, сохраняется по `id` и не теряется. Метки хранятся в
`map.landmarks` (раскладка), `map.landmarkSprites` (спрайты по `id`) и `map.openLandmarks`
(открытие) — тоже независимо и в любом порядке.

### Вкладка и отрисовка

Страница разделена на вкладки «Ресурсы» и «Карта»
([`index.html`](../packages/dreaddelusion/page/index.html:19)); переключение — в
[`app.js`](../packages/dreaddelusion/page/app.js:14). При переходе на «Карту» вызывается
[`DDMapView.render`](../packages/dreaddelusion/page/map-view.js:193), потому что у скрытого canvas
нулевой размер.

[`DDMapView`](../packages/dreaddelusion/page/map-view.js:1) рисует карту на canvas:

- в canvas с отступом вписывается объединение прямоугольников **открытых** регионов и **открытых
  меток** (весь контейнер, если ничего не открыто);
- для каждого региона из `map.regions`, чей `id` есть в `map.open` и для которого есть спрайт,
  изображение растягивается на прямоугольник `(x,y,w,h)` — это экранный прямоугольник спрайта,
  посчитанный плагином. Игра отображает всю текстуру региона на слот, поэтому спрайт стоит на своём
  месте внутри текстуры, а не по центру слота. Раньше спрайт вписывался в слот по аспекту — у
  регионов с разным аспектом `textureRect` масштаб получался разным, и дороги/река не сходились на
  стыках (проблема 3);
- **метки рисуются независимо** от того, открыт ли регион под ними (метка может быть в «пустом»
  месте): для каждой метки из `map.landmarks`, чей `id` есть в `map.openLandmarks` и для которой
  есть спрайт в `map.landmarkSprites`, изображение растягивается на её прямоугольник. Нераскрытые
  метки (нет в `map.openLandmarks`) не рисуются, хотя их раскладка/спрайт и присутствуют;
- поверх рисуется маркер игрока.

### Позиция игрока

Позиция игрока в координатах контейнера (та же система, что у регионов):

```
playerX = (1 - west) * width
playerY = south * height
```

Маркер не рисуется, пока `(south, west) == (0, 0)` — до первого открытия карты за сессию позиция
невалидна.

### Зум и пан

[`DDMapView`](../packages/dreaddelusion/page/map-view.js:1) поддерживает зум колесом
([`zoomAt`](../packages/dreaddelusion/page/map-view.js:114)) и пинчем, пан — перетаскиванием. Пределы:
`zoom ∈ [1, 8]` (1 = вписать **открытые регионы**), пан ограничен так, чтобы карта не уходила за края
canvas.

Начальный вид вписывает не весь контейнер 4500×4500, а объединение слотов **открытых** регионов и
**открытых меток** ([`viewRect`](../packages/dreaddelusion/page/map-view.js:35)): иначе открытый
регион занимал бы малую часть экрана, а метка в неоткрытой области уходила бы за экран. Когда
ничего не открыто, вписывается весь контейнер.

### Тап по метке

Тап (одиночное нажатие без смещения больше порога `TAP_SLOP`, см.
[`handleTap`](../packages/dreaddelusion/page/map-view.js:285)) переводит экранную точку в координаты
контейнера и выбирает ближайшую **открытую** метку, чей прямоугольник (с небольшим отступом в
экранных пикселях) содержит точку. При попадании метка активируется **сразу** (без необходимости
двигать viewport): её спрайт вырастает до `LANDMARK_ACTIVE_SCALE` (×1.4) с короткой ease-out
анимацией ([`animateActive`](../packages/dreaddelusion/page/map-view.js:100), без обводки-кольца), и
рядом появляется подпись с названием; затем масштаб карты увеличивается (`zoom *= 1.5`, с
ограничением). Подпись рисуется в **экранных пикселях** (трансформация сброшена к `dpr`), поэтому
читается при любом зуме. Промах плавно возвращает метку к обычному масштабу (та же анимация) и
снимает выделение. Порог `TAP_SLOP` отличает тап от пана.

## Ограничения размера

Суммарный оригинал всех 17 спрайтов — ~15 МБ Base64, поэтому:

- раскладка и спрайты идут **разными сообщениями** (то же для меток: `map_landmarks` отдельно от
  `map_landmark`);
- каждый спрайт даунскейлится ([`PixelResampler.Downscale`](../src/game-adapter/PixelResampler.cs:11),
  box-фильтр) до ≤ 900 000 символов Base64
  ([`EncodeBounded`](../src/game-adapter/MapSpriteProvider.cs:144)). Лимит поднят с 350 000 (при нём
  даунскейлились **все** регионы, ×2–×4) почти до предела строки DroidDeck (1 МиБ), поэтому мелкие и
  средние регионы уходят в полном разрешении, а крупные (`endgameSE` ~1496×1143, `clockworkMid`
  ~812×1331) уменьшаются меньше. Спрайты меток малы (текстура 150×150), но кодируются тем же
  `EncodeBounded` с тем же лимитом.

## Производительность

- Спрайты и раскладка извлекаются **один раз** за игровой контекст и кешируются; на каждом тике
  читается только `activeSelf` регионов и позиция игрока.
- `map_assets`/`map_asset` уходят один раз (и после переподключения); `map_state` — только при
  изменении.
- Измеренный темп кадров с открытой картой: **0.1–0.3 % кадров вне ритма** (окно 30 с) — карта не
  роняет FPS. См. [`performance.md`](performance.md).

## Тесты

| Тест | Что проверяет |
|---|---|
| [`MapTests`](../tests/MapTests.cs:1) | Раскладка, ресемплер, ограничение размера, сравнение, сериализация (в т.ч. `map_landmarks`/`map_landmark`), провайдер |
| [`ReaderTests`](../tests/ReaderTests.cs:1) | Кеш спрайтов/меток карты переживает незагруженный регион; смена контекста его сбрасывает |
| [`RuntimeTests`](../tests/RuntimeTests.cs:1) | `map_assets`/`map_landmarks` и `map_state` переотправляются после переподключения |
| [`test-page.cjs`](../packages/dreaddelusion/preview/test-page.cjs:1) | Разбор `map_*` (в т.ч. меток), устойчивость store к порядку, отрисовка (спрайт растягивается на прямоугольник региона, метки, маркер игрока), тап → зум + подпись |

## Ограничения

- Данные получены на одном устройстве и версии игры; имена полей могут отличаться в других версиях
  (каждое чтение защищено `try/catch` + `logOnce`).
- Регионы активируются вызовом `MapUserInterface.RefreshData()` один раз на контекст; если в
  другой версии игры метод переименован/недоступен, карта снова появится только после открытия
  игровой карты (прежнее поведение).
- `hasCompass` и `GetPlayerMapPos` валидны только после первого открытия карты за сессию.
- `areaList`/`landmarkList`/active-регионы на проверенном сохранении пусты и не используются.
- Зум/пан на устройстве не проверялись инъекцией мультитач-жестов (`adb shell input` не умеет
  пинч); математика трансформаций покрыта офлайн-тестом.
- Метки локаций передаются (см. раздел «Метки локаций»); источник — дети `landmarkParent`, ID —
  `titleKey`, название — `DelusionTextFiles.GetText` с fallback-таблицей. На проверенном сохранении
  открыто 14 из 47 меток.

## Связанные документы

- Формат сообщений: [`protocol.md`](protocol.md)
- Работа с игрой: [`game-adapter.md`](game-adapter.md)
- Архитектура: [`architecture.md`](architecture.md)
- Производительность: [`performance.md`](performance.md)
- Отчёт probe-сборки: [`MAP-PROBE-REPORT.md`](../../docs/map/MAP-PROBE-REPORT.md:1)
- Отчёт probe меток: [`MAP-LANDMARKS-PROBE-REPORT.md`](../../docs/map/MAP-LANDMARKS-PROBE-REPORT.md:1)
