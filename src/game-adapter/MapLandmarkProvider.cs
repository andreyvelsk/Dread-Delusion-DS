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
        ["LMRK_FARM"] = "Inquisition Raid",
        ["LMRK_TREE"] = "Hollow Tree",
        ["LMRK_RIVER"] = "Vertical Shell",
        ["LMRK_HALLOWTOWN"] = "Sanctuary",
        ["LMRK_MAUSOLEUM_S"] = "Southern Mausoleum",
        ["LMRK_FLESH"] = "Tya's Penitent Flesh Farm",
        ["LMRK_SEPULCHRE"] = "Sepulchre",
        ["LMRK_VELA"] = "Vela's Fortress",
        ["LMRK_BELLTOWER"] = "Belltower",
        ["LMRK_DUNGEON"] = "Pegut's Shrine",
        ["LMRK_TOWER"] = "Bandit Tower",
        ["LMRK_TYPHOS"] = "The Golden Typhos",
        ["LMRK_CASTLE"] = "Holy Castle",
        ["LMRK_CARTO_HW"] = "Cartographer's Tent",
        ["LMRK_WITCH"] = "Strange House",
        ["LMRK_EMBERIAN"] = "Emberian Vault",
        ["LMRK_ACADEMY"] = "Academy of Erudites",
        ["LMRK_WIKKAN_ISLE"] = "Wiccan Isle",
        ["LMRK_RIBS"] = "Rib Castle",
        ["LMRK_WYRM"] = "Sentient Wyrm",
        ["LMRK_MAUSOLEUM_N"] = "Northern Mausoleum",
        ["LMRK_RHYDDER"] = "Lord Rhydder's Estate",
        ["LMRK_DUCHESS"] = "Duchess's Manor",
        ["LMRK_VERDANT"] = "Ruins of the Verdant Kingdom",
        ["LMRK_CADAVERKEEP"] = "Cadaver Keep",
        ["LMRK_RUSTBURG"] = "Rustburg",
        ["LMRK_EMBERIANDUNGEON"] = "Emberian Vault",
        ["LMRK_THORNWOOD"] = "Thornwood Estate",
        ["LMRK_KNIGHTHIDEOUT"] = "Emberian Ruins",
        ["LMRK_UNTRUTHS"] = "Library of Untruths",
        ["LMRK_FERROPOLIS"] = "Ferropolis",
        ["LMRK_CLEANUPCAMP"] = "Cleanup Camp",
        ["LMRK_FROST"] = "Dreamer's Refuge",
        ["LMRK_OBJGRAVEYARD"] = "Object Graveyard",
        ["LMRK_VISIONWORKS"] = "Royal Vision Works",
        ["LMRK_PROGRESS"] = "Fallen City of Progress",
        ["LMRK_BEACON"] = "Royal Beacon",
        ["LMRK_DIGGER"] = "Drilling Machine",
        ["LMRK_MOROZOV"] = "Morozov's Tower",
        ["LMRK_ROTTENONIONS"] = "Rotten Onions",
        ["LMRK_SACREDSHROOM"] = "Sacred Mushroom",
        ["LMRK_PWYLLVILLAGE"] = "Pwyll Village",
        ["LMRK_MECH"] = "Machine of the God War",
        ["LMRK_GODSKELETON"] = "God's Skeleton",
        ["LMRK_SNAIL"] = "Secret Shop",
        ["LMRK_CRASHEDSHIP"] = "Crashed Emberian Ship",
        ["LMRK_MOLLUSC"] = "Castle of the Mollusc Coven"
    };

    private IReadOnlyList<MapLandmarkAsset>? _assets;
    private int _contextId;
    private bool _extractFailureLogged;

    public void Clear() { _assets = null; _contextId = 0; _extractFailureLogged = false; }

    /// <summary>
    /// Returns the cached landmark assets, extracting them on first access (or when the game
    /// context changes). Returns <c>null</c> when the landmark container is unavailable or no
    /// landmark could be read.
    /// </summary>
    public IReadOnlyList<MapLandmarkAsset>? TryRead(MapUserInterface mapUI, int contextId)
        => TryGetAssets(mapUI, contextId);

    /// <summary>
    /// Reads the open/closed state of every landmark live from the game objects, exactly like
    /// <see cref="MapSpriteProvider.ReadOpenState"/> does for the regions: it walks the children of
    /// <c>landmarkParent</c> and reads each landmark's <c>activeSelf</c> and id (<c>titleKey</c>).
    /// This does not depend on the extracted assets, so the open state is still reported when the
    /// page already holds the static assets (<c>includeAssets:false</c>) and the provider cache was
    /// never populated. Only the active landmarks are read, so it stays cheap on every tick.
    /// </summary>
    public IReadOnlyList<string> ReadOpen(MapUserInterface mapUI)
    {
        var open = new List<string>();
        try
        {
            var parent = GetMember(mapUI, "landmarkParent") as GameObject;
            if (parent == null) return open;
            var parentTransform = parent.transform;
            if (parentTransform == null) return open;
            int childCount = parentTransform.childCount;
            var seen = new HashSet<string>();
            for (int i = 0; i < childCount; i++)
            {
                var child = parentTransform.GetChild(i);
                var go = child == null ? null : child.gameObject;
                if (go == null || !go.activeSelf) continue;
                var titleKey = ReadTitleKey(go);
                var id = string.IsNullOrEmpty(titleKey) ? go.name : titleKey!;
                if (seen.Add(id)) open.Add(id);
            }
        }
        catch { }
        return open;
    }

    private IReadOnlyList<MapLandmarkAsset>? TryGetAssets(MapUserInterface mapUI, int contextId)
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
            var landmarks = new List<MapLandmarkAsset>();
            var ids = new HashSet<string>();
            var skipped = new List<string>();
            for (int i = 0; i < childCount; i++)
            {
                var child = parentTransform.GetChild(i);
                var go = child == null ? null : child.gameObject;
                var asset = TryReadLandmark(go, container, width, height, out var skipReason);
                if (asset == null) { skipped.Add($"{i}:{skipReason ?? "unknown"}"); continue; }
                if (!ids.Add(asset.Id)) { skipped.Add($"{i}:duplicate"); continue; }
                landmarks.Add(asset);
            }
            MapSpriteProvider.Log?.Invoke($"[MAPLANDMARK] extracted={landmarks.Count} skipped=[{string.Join(",", skipped)}]");
            if (landmarks.Count == 0) return null;
            _assets = landmarks;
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

    private static MapLandmarkAsset? TryReadLandmark(GameObject? go, RectTransform container, int containerWidth, int containerHeight, out string? skipReason)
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
            return asset;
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