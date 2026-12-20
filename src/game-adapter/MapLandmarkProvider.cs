using System.Collections.Generic;
using System.Reflection;
using DreadDelusionCompanion.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace DreadDelusionCompanion.GameAdapter;

/// <summary>
/// Extracts the map location landmarks (their sprite, rectangle and localized name) from
/// <see cref="MapUserInterface.landmarkParent"/> and caches them per game context.
/// <para>
/// The probe (MAP-LANDMARKS-PROBE-REPORT.md) established that the <c>landmarks</c> array is a
/// subset with a duplicate, while the children of <c>landmarkParent</c> cover both landmark
/// categories (map and region landmarks) exactly once. The landmark id is
/// <c>MapLandmark.mouseOverTooltip.titleKey</c> (stable, always available); the localized name
/// comes from <c>DelusionTextFiles.instance.GetText(titleKey)</c>, which works before the map is
/// opened. A static fallback table covers a different game version/localization.
/// </para>
/// <para>
/// The sprites and layout are static for a given context, so they are extracted once; afterwards
/// only the open/closed state (<c>GameObject.activeSelf</c>) of each landmark is read per tick.
/// Every game field read is guarded by <c>try/catch</c>.
/// </para>
/// </summary>
internal sealed class MapLandmarkProvider
{
    // Fallback localized names from the landmark probe (MAP-LANDMARKS-PROBE-REPORT.md §8). Used
    // when DelusionTextFiles is unavailable or returns an empty string (other localization/version).
    private static readonly Dictionary<string, string> FallbackNames = new()
    {
        ["LMRK_FARM"] = "Облава Инквизиции",
        ["LMRK_TREE"] = "Дуплистое Дерево",
        ["LMRK_RIVER"] = "Вертикальная Раковина",
        ["LMRK_HALLOWTOWN"] = "Святыня",
        ["LMRK_MAUSOLEUM_S"] = "Южный Мавзолей",
        ["LMRK_FLESH"] = "Плотоферма Покаянницы Таи",
        ["LMRK_SEPULCHRE"] = "Усыпальница",
        ["LMRK_VELA"] = "Крепость Велы",
        ["LMRK_BELLTOWER"] = "Колокольня",
        ["LMRK_DUNGEON"] = "Пэгутово Капище",
        ["LMRK_TOWER"] = "Разбойничья Башня",
        ["LMRK_TYPHOS"] = "«Золотой Тифос»",
        ["LMRK_CASTLE"] = "Святой Замок",
        ["LMRK_CARTO_HW"] = "Палатка Картографа",
        ["LMRK_WITCH"] = "Странный Дом",
        ["LMRK_EMBERIAN"] = "Тленийское Хранилище",
        ["LMRK_ACADEMY"] = "Академия Эрудитов",
        ["LMRK_WIKKAN_ISLE"] = "Викканский Остров",
        ["LMRK_RIBS"] = "Замок Рёбер",
        ["LMRK_WYRM"] = "Разумный Змей",
        ["LMRK_MAUSOLEUM_N"] = "Северный Мавзолей",
        ["LMRK_RHYDDER"] = "Поместье Лорда Риддера",
        ["LMRK_DUCHESS"] = "Усадьба Герцогини",
        ["LMRK_VERDANT"] = "Руины Цветущего Царства",
        ["LMRK_CADAVERKEEP"] = "Крепость Кадавров",
        ["LMRK_RUSTBURG"] = "Ржавгород",
        ["LMRK_EMBERIANDUNGEON"] = "Тленийское Хранилище",
        ["LMRK_THORNWOOD"] = "Усадьба Торнвуд",
        ["LMRK_KNIGHTHIDEOUT"] = "Тленийские Руины",
        ["LMRK_UNTRUTHS"] = "Библиотека Неправд",
        ["LMRK_FERROPOLIS"] = "Феррополь",
        ["LMRK_CLEANUPCAMP"] = "Лагерь Ликвидаторов",
        ["LMRK_FROST"] = "Приют Сновидца",
        ["LMRK_OBJGRAVEYARD"] = "Кладбище Объектов",
        ["LMRK_VISIONWORKS"] = "Королевский Комбинат Видений",
        ["LMRK_PROGRESS"] = "Погибший Город Прогресс",
        ["LMRK_BEACON"] = "Королевский Маяк",
        ["LMRK_DIGGER"] = "Буровая Машина",
        ["LMRK_MOROZOV"] = "Башня Морозовой",
        ["LMRK_ROTTENONIONS"] = "Гнилые Луковицы",
        ["LMRK_SACREDSHROOM"] = "Священный Гриб",
        ["LMRK_PWYLLVILLAGE"] = "Деревня Пуйл",
        ["LMRK_MECH"] = "Машина времён Войны Богов",
        ["LMRK_GODSKELETON"] = "Скелет Бога",
        ["LMRK_SNAIL"] = "Тайная Лавка",
        ["LMRK_CRASHEDSHIP"] = "Разбившийся Тленийский Корабль",
        ["LMRK_MOLLUSC"] = "Замок Ковена Моллюска"
    };

    /// <summary>One extracted landmark plus its live <see cref="GameObject"/> for the open state.</summary>
    private sealed record Entry(MapLandmarkAsset Asset, GameObject? Object);

    private sealed record Assets(List<Entry> Entries, IReadOnlyList<MapLandmarkAsset> Landmarks);

    private Assets? _assets;
    private int _contextId;
    private bool _extractFailureLogged;

    public void Clear() { _assets = null; _contextId = 0; _extractFailureLogged = false; }

    /// <summary>
    /// Returns the cached landmark assets, extracting them on first access (or when the game
    /// context changes). Returns <c>null</c> when the landmark container is unavailable or no
    /// landmark could be read.
    /// </summary>
    public IReadOnlyList<MapLandmarkAsset>? TryRead(MapUserInterface mapUI, int contextId)
        => TryGetAssets(mapUI, contextId)?.Landmarks;

    /// <summary>
    /// Reads the open/closed state of every cached landmark. Cheap (one <c>activeSelf</c> per
    /// landmark) and safe to call on every tick.
    /// </summary>
    public IReadOnlyList<string> ReadOpen()
    {
        var open = new List<string>();
        var entries = _assets?.Entries;
        if (entries == null) return open;
        try
        {
            foreach (var entry in entries)
                if (entry.Object != null && entry.Object.activeSelf) open.Add(entry.Asset.Id);
        }
        catch { }
        return open;
    }

    private Assets? TryGetAssets(MapUserInterface mapUI, int contextId)
    {
        if (_assets != null && _contextId == contextId) return _assets;
        try
        {
            var container = mapUI.mapFullTransform;
            if (container == null) return null;
            int width = (int)container.sizeDelta.x;
            int height = (int)container.sizeDelta.y;
            if (width <= 0 || height <= 0) return null;
            var parent = GetMember(mapUI, "landmarkParent") as GameObject;
            if (parent == null) return null;
            var parentTransform = parent.transform;
            if (parentTransform == null) return null;
            int childCount = parentTransform.childCount;
            if (childCount <= 0) return null;
            var entries = new List<Entry>();
            var ids = new HashSet<string>();
            var skipped = new List<string>();
            for (int i = 0; i < childCount; i++)
            {
                var child = parentTransform.GetChild(i);
                var go = child == null ? null : child.gameObject;
                var entry = TryReadLandmark(go, container, width, height, out var skipReason);
                if (entry == null) { skipped.Add($"{i}:{skipReason ?? "unknown"}"); continue; }
                if (!ids.Add(entry.Asset.Id)) { skipped.Add($"{i}:duplicate"); continue; }
                entries.Add(entry);
            }
            MapSpriteProvider.Log?.Invoke($"[MAPLANDMARK] extracted={entries.Count} skipped=[{string.Join(",", skipped)}]");
            if (entries.Count == 0) return null;
            var landmarks = new MapLandmarkAsset[entries.Count];
            for (int i = 0; i < entries.Count; i++) landmarks[i] = entries[i].Asset;
            _assets = new Assets(entries, landmarks);
            _contextId = contextId;
            return _assets;
        }
        catch (Exception e)
        {
            if (!_extractFailureLogged)
            {
                _extractFailureLogged = true;
                MapSpriteProvider.Log?.Invoke($"[MAPLANDMARK] extract failed: {e.GetType().Name} {e.Message}");
            }
            return null;
        }
    }

    private static Entry? TryReadLandmark(GameObject? go, RectTransform container, int containerWidth, int containerHeight, out string? skipReason)
    {
        skipReason = null;
        if (go == null) { skipReason = "no-gameobject"; return null; }
        try
        {
            var image = go.GetComponent<Image>();
            if (image == null) image = go.GetComponentInChildren<Image>(true);
            if (image == null) { skipReason = "no-image"; return null; }
            var sprite = image.sprite;
            if (sprite == null) { skipReason = "no-sprite"; return null; }
            var rgba = SpritePixelReader.TryRead(sprite, out int w, out int h);
            if (rgba == null) { skipReason = "pixel-read-failed"; return null; }
            var rt = image.rectTransform;
            if (rt == null) { skipReason = "no-recttransform"; return null; }
            var titleKey = ReadTitleKey(go);
            var id = string.IsNullOrEmpty(titleKey) ? go.name : titleKey!;
            var name = ResolveName(id);
            var icon = MapSpriteProvider.EncodeBounded(id, w, h, rgba);
            // Landmarks are direct children of the landmark container (inside Map_Full), but take
            // the centre in the map container's local space like the regions do.
            var center = container.InverseTransformPoint(rt.position);
            var layout = MapLayout.Compute(center.x, center.y, rt.sizeDelta.x, rt.sizeDelta.y, containerWidth, containerHeight);
            var tex = sprite.texture;
            var rect = sprite.textureRect;
            // Same mapping as the regions: the whole texture is drawn into the slot, so the sprite
            // (a textureRect sub-rectangle) is placed at textureRect * scale, not centred.
            double scaleX = tex != null && tex.width > 0 ? rt.sizeDelta.x / tex.width : 1;
            double scaleY = tex != null && tex.height > 0 ? rt.sizeDelta.y / tex.height : 1;
            double spriteX = layout.X + rect.x * scaleX;
            double spriteY = layout.Y + (tex != null ? tex.height - rect.y - rect.height : 0) * scaleY;
            double spriteW = rect.width * scaleX;
            double spriteH = rect.height * scaleY;
            var asset = new MapLandmarkAsset(id, name, icon, spriteX, spriteY, spriteW, spriteH,
                rt.localRotation.eulerAngles.z, rt.localScale.x, rt.localScale.y);
            MapSpriteProvider.Log?.Invoke($"[MAPLANDMARK] landmark={id} go={go.name} name=\"{name}\" activeSelf={go.activeSelf} sprite={sprite.name} spriteSize={w}x{h} rect=({spriteX:0.#},{spriteY:0.#},{spriteW:0.#},{spriteH:0.#}) base64={icon.Length}");
            return new Entry(asset, go);
        }
        catch (Exception e) { skipReason = "exception:" + e.GetType().Name; return null; }
    }

    /// <summary>Reads <c>MapLandmark.mouseOverTooltip.titleKey</c> (the stable landmark id).</summary>
    private static string? ReadTitleKey(GameObject go)
    {
        try
        {
            var landmark = go.GetComponent<MapLandmark>();
            if (landmark == null) return null;
            var tooltip = GetMember(landmark, "mouseOverTooltip");
            var key = GetMember(tooltip, "titleKey") as string;
            return string.IsNullOrEmpty(key) ? null : key;
        }
        catch { return null; }
    }

    /// <summary>
    /// Localized landmark name: <c>DelusionTextFiles.instance.GetText(titleKey)</c>, falling back
    /// to the probe-derived static table and finally to the id itself.
    /// </summary>
    private static string ResolveName(string titleKey)
    {
        var localized = TryLocalize(titleKey);
        if (!string.IsNullOrEmpty(localized)) return localized!;
        if (FallbackNames.TryGetValue(titleKey, out var fallback)) return fallback;
        return titleKey;
    }

    private static string? TryLocalize(string titleKey)
    {
        try
        {
            var textFiles = DelusionTextFiles.instance;
            if (textFiles == null) return null;
            var text = textFiles.GetText(titleKey);
            return string.IsNullOrEmpty(text) ? null : text;
        }
        catch { return null; }
    }

    private static object? GetMember(object? obj, string name)
    {
        if (obj == null) return null;
        var type = obj.GetType();
        var property = type.GetProperty(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (property != null) return property.GetValue(obj);
        var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        return field?.GetValue(obj);
    }
}