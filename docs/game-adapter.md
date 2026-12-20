# Игровой адаптер

Адаптер связывает компаньон с внутренними типами Dread Delusion. Он читает состояние и выполняет
команды **только в главном потоке Unity**, через Harmony-патчи.

## Harmony-хуки

Устанавливаются в [`CompanionPlugin.Load`](../src/CompanionPlugin.cs:19):

| Патч | Метод игры | Назначение |
|---|---|---|
| `dreaddelusion.companion` | `DelusionStats.SlowUpdate` (postfix) | Чтение состояния и публикация снимка |
| `dreaddelusion.companion.commands` | `DelusionPlayerActions.Update` (postfix) | Обработка одной команды за кадр |

`SlowUpdate` вызывается игрой периодически (не каждый кадр), поэтому чтение состояния не привязано
к частоте кадров. `Update` вызывается каждый кадр — команды обрабатываются по одной, чтобы не
блокировать кадр.

## Чтение состояния

[`DreadDelusionV1Reader.Read`](../src/game-adapter/DreadDelusionV1Reader.cs:34):

1. Проверяет, что `characterStats` и регион доступны. Если регион не загружен
   (`currentMasterRegion == 0`) — возвращает `ResourceSnapshot.Unavailable` и очищает кеш иконок.
2. При смене экземпляра `DelusionStats` (новый игровой контекст) сбрасывает кеш иконок.
3. Читает ресурсы: `currentHealth`/`maxHealth`, `currentMana`/`maxMana`,
   `currentStamina`/`maxStamina`. Значение отбрасывается, если максимум ≤ 0 или текущее не конечно.
4. Читает быстрые ячейки из `DelusionEquipment.instance.eqpUseables` (массив из 6 элементов).

### Быстрые ячейки

[`ReadSlots`](../src/game-adapter/DreadDelusionV1Reader.cs:53) для каждой непустой ячейки собирает:

- `itemInstanceID` — идентификатор экземпляра;
- `item.itemID` — игровой идентификатор;
- `ReturnItemName()` — отображаемое имя;
- `rarity` — редкость;
- `amount` — количество;
- иконку через [`QuickSlotSpriteProvider`](../src/game-adapter/QuickSlotSpriteProvider.cs:14).

Активный индекс берётся из `CharacterStats.itemQuickSlot`. Если массив ячеек недоступен или имеет
неверную длину, возвращается `QuickSlotSnapshot.Unavailable` с причиной.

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

## Выполнение команды

[`DreadDelusionV1Reader.Use`](../src/game-adapter/DreadDelusionV1Reader.cs:12) выполняет строгую
последовательность проверок, прежде чем вызвать игровое действие:

1. **Состояние мира**: `characterStats`, `DelusionPlayerActions`, `DelusionRegions` доступны;
   регион загружен; игрок активен (`CheckIfPlayerActive`); `Time.timeScale != 0`; команда не истекла.
2. **Состояние ячеек**: массив из 6 элементов; снимок доступен; `state.Version == command.StateVersion`.
3. **Предмет**: в ячейке `command.Index` лежит предмет с совпадающими `itemInstanceID` и `itemID`.
4. **Активный слот**: если `itemQuickSlot != command.Index`, слот переключается через
   `DelusionEquipment.SwitchItem` (не более 6 раз), затем проверка повторяется.
5. **Действие**: вызывается `DelusionPlayerActions.QuickUseItem`.

Если любая проверка не проходит, команда отклоняется (`ok: false`) без побочных эффектов. Это
защищает от использования не того предмета при устаревшем состоянии.

## Защита от повторов и устаревания

- **TTL**: команда содержит `expiresAtMs`; просроченные отбрасываются при приёме и при выполнении.
- **Дедупликация**: `CommandDeduplicator` не принимает повторный `requestId` в течение 10 секунд.
- **Версия состояния**: `stateVersion` связывает команду со снимком, на котором она основана.
- **Очередь**: не более 32 команд; обрабатывается по одной за кадр.

## Ограничения адаптера

- Адаптер привязан к типам Dread Delusion (`DelusionStats`, `DelusionEquipment`,
  `DelusionPlayerActions`, `DelusionRegions`). Для другой игры нужен свой адаптер.
- `QuickUseItem` использует **текущий** активный слот; выбор конкретного предмета выполняется
  переключением слота, а не прямой адресацией.
- Иконки крупнее 128×128 не передаются.
- Семантика игровых действий (анимация, эффект, расход) не проверяется адаптером — он лишь
  вызывает игровой метод и сообщает результат вызова.
