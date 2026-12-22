using System.Collections.Generic;
using DreadDelusionCompanion.Domain;
using UnityEngine;
using UnityEngine.UI;

namespace DreadDelusionCompanion.GameAdapter;

/// <summary>
/// Extracts the map region sprites and their layout from <see cref="MapUserInterface"/>.
/// <para>
/// The sprites and layout are static for a given game context, so they are extracted once and
/// cached; afterwards only the open/closed state of each region is read. Unlike the quick-slot
/// icon provider there is no 128x128 limit, but each region's PNG data URL is kept below the
/// transport line limit (downscaled as a last resort).
/// </para>
/// </summary>
internal sealed class MapSpriteProvider
{
    private static readonly string[] RegionNames =
    {
        "hallowMid", "hallowWest", "hallowEast", "hallowSouth",
        "endlessNorth", "endlessMid", "endlessSouth",
        "clockworkNorth", "clockworkMid", "clockworkSouth",
        "endgameNE", "endgameNW", "endgameSE", "endgameSW",
        "pwyllNorth", "pwyllEast", "pwyllWest"
    };

    // Keep each region's PNG data URL within the page's Base64 limit (and well below DroidDeck's
    // 1 MiB line limit). The limit is set close to the transport maximum so that as few regions as
    // possible are downscaled: at 350 000 every region was downscaled (x2-x4), which visibly
    // blurred the map. Measured originals reach ~2.26 MB (endgameSE), so the largest regions are
    // still downscaled, but the smaller ones are now sent at full resolution.
    private const int MaxAssetBase64 = 900_000;

    /// <summary>Optional one-shot diagnostic sink (set by the plugin) for measuring asset sizes.</summary>
    internal static System.Action<string>? Log;

    private sealed record Assets(int Width, int Height, IReadOnlyList<MapRegionAsset> Regions, string Background,
        string PlayerIcon, double PlayerIconW, double PlayerIconH);

    private Assets? _assets;
    private int _contextId;

    public void Clear() { _assets = null; _contextId = 0; }

    /// <summary>
    /// Returns the cached map assets, extracting them on first access (or when the game context
    /// changes). Returns <c>null</c> if the map UI or its sprites are unavailable.
    /// </summary>
    public MapSnapshot? TryRead(MapUserInterface mapUI, int contextId)
    {
        var assets = TryGetAssets(mapUI, contextId);
        if (assets == null) return null;
        return new MapSnapshot(assets.Width, assets.Height, assets.Regions,
            Array.Empty<MapLandmarkAsset>(), ReadOpen(mapUI), Array.Empty<string>(), 0, 0, 0,
            assets.Background, assets.PlayerIcon, assets.PlayerIconW, assets.PlayerIconH);
    }

    /// <summary>
    /// Reads only the open/closed state of every region (no sprite extraction). Used when the page
    /// already holds the assets, so the dynamic <c>map_state</c> keeps flowing without re-extracting
    /// a single sprite or touching the asset cache.
    /// </summary>
    public IReadOnlyList<string> ReadOpenState(MapUserInterface mapUI) => ReadOpen(mapUI);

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
            var regions = new List<MapRegionAsset>();
            var extracted = new List<string>();
            var skipped = new List<string>();
            foreach (var name in RegionNames)
            {
                var asset = TryReadRegion(mapUI, name, container, width, height, out var skipReason);
                if (asset != null) { regions.Add(asset); extracted.Add(name); }
                else skipped.Add($"{name}:{skipReason ?? "unknown"}");
            }
            // The parchment background (map_incomplete on Map_Full) is static, so it is extracted
            // once together with the regions and cached. It may be unavailable (older versions), in
            // which case the page falls back to the design-token colour.
            string background = ReadBackground(mapUI);
            // The player marker sprite (playerIcon) is static too; extracted once with the regions.
            // Its size is taken from playerIconRect.sizeDelta so the page draws it at the same scale
            // as the map and the landmarks. Unavailable in older versions -> the page keeps the
            // fallback circle.
            ReadPlayerIcon(mapUI, out string playerIcon, out double playerIconW, out double playerIconH);
            Log?.Invoke($"[MAPDIAG] extracted=[{string.Join(",", extracted)}] skipped=[{string.Join(",", skipped)}] background={background.Length} playerIcon={playerIcon.Length}");
            if (regions.Count == 0) return null;
            _assets = new Assets(width, height, regions, background, playerIcon, playerIconW, playerIconH);
            _contextId = contextId;
            return _assets;
        }
        catch { return null; }
    }

    private static IReadOnlyList<string> ReadOpen(MapUserInterface mapUI)
    {
        var open = new List<string>();
        try
        {
            foreach (var name in RegionNames)
            {
                var go = GetRegion(mapUI, name);
                if (go != null && go.activeSelf) open.Add(name);
            }
        }
        catch { }
        return open;
    }

    /// <summary>
    /// Extracts the map's parchment background: the <c>map_incomplete</c> sprite on the
    /// <c>Map_Full</c> image (the map container root). The sprite is stretched over the whole
    /// container in the game, so the page draws it at <c>(0, 0, Width, Height)</c>. Returns an empty
    /// string when the sprite is unavailable (the page then uses its design-token background).
    /// <para>
    /// The background is encoded at <b>full resolution</b> — it is a single texture stretched over
    /// the whole map, so any downscaling is immediately visible. The transport line limit is worked
    /// around by splitting the data URL into chunks on send (see
    /// <see cref="CompanionRuntime.PublishMap"/>), not by shrinking the image.
    /// </para>
    /// </summary>
    private static string ReadBackground(MapUserInterface mapUI)
    {
        try
        {
            var go = mapUI.mapFullTransform != null ? mapUI.mapFullTransform.gameObject : null;
            if (go == null) return "";
            var image = go.GetComponent<Image>();
            if (image == null) image = go.GetComponentInChildren<Image>(true);
            if (image == null) return "";
            var sprite = image.sprite;
            if (sprite == null) return "";
            var rgba = SpritePixelReader.TryRead(sprite, out int w, out int h);
            if (rgba == null) return "";
            var icon = PngEncoder.DataUrl(w, h, rgba, System.IO.Compression.CompressionLevel.Optimal);
            Log?.Invoke($"[MAPDIAG] background sprite={sprite.name} texSize={w}x{h} base64={icon.Length}");
            return icon;
        }
        catch { return ""; }
    }

    /// <summary>
    /// Extracts the player marker sprite: the <c>Image</c> on <c>MapUserInterface.playerIcon</c>
    /// (the red square with a cross). The marker's on-screen size is taken from
    /// <c>playerIconRect.sizeDelta</c> (its parent is <c>Map_Full</c>, so the size is already in
    /// container units) so the page draws it at the same scale as the map and the landmarks. The
    /// sprite is small, so it is encoded with the same bounded encoder as the regions. Returns an
    /// empty icon and zero size when the sprite is unavailable (the page then keeps its fallback
    /// circle).
    /// </summary>
    private static void ReadPlayerIcon(MapUserInterface mapUI, out string icon, out double width, out double height)
    {
        icon = ""; width = 0; height = 0;
        try
        {
            var go = mapUI.playerIcon;
            if (go == null && mapUI.playerIconRect != null) go = mapUI.playerIconRect.gameObject;
            if (go == null) return;
            var image = go.GetComponent<Image>();
            if (image == null) image = go.GetComponentInChildren<Image>(true);
            if (image == null) return;
            var sprite = image.sprite;
            if (sprite == null) return;
            var rgba = SpritePixelReader.TryRead(sprite, out int w, out int h);
            if (rgba == null) return;
            icon = EncodeBounded("playerIcon", w, h, rgba);
            var rt = image.rectTransform;
            if (rt != null)
            {
                width = rt.sizeDelta.x * rt.localScale.x;
                height = rt.sizeDelta.y * rt.localScale.y;
            }
            // Fall back to the sprite's own size when the rect is unavailable, so the marker is
            // still drawn at a sensible scale.
            if (width <= 0 || height <= 0) { width = w; height = h; }
            Log?.Invoke($"[MAPDIAG] playerIcon sprite={sprite.name} spriteSize={w}x{h} size=({width:0.#},{height:0.#}) base64={icon.Length}");
        }
        catch { }
    }

    private static MapRegionAsset? TryReadRegion(MapUserInterface mapUI, string name, RectTransform container, int containerWidth, int containerHeight, out string? skipReason)
    {
        skipReason = null;
        try
        {
            var go = GetRegion(mapUI, name);
            if (go == null) { skipReason = "no-gameobject"; return null; }
            var image = go.GetComponent<Image>();
            if (image == null) image = go.GetComponentInChildren<Image>(true);
            if (image == null) { skipReason = "no-image"; return null; }
            var sprite = image.sprite;
            if (sprite == null) { skipReason = "no-sprite"; return null; }
            var rgba = SpritePixelReader.TryRead(sprite, out int w, out int h);
            if (rgba == null) { skipReason = "pixel-read-failed"; return null; }
            var rt = image.rectTransform;
            if (rt == null) { skipReason = "no-recttransform"; return null; }
            var icon = EncodeBounded(name, w, h, rgba, out int pngW, out int pngH, out int factor);
            // The regions are children of intermediate containers (e.g. Hallow_MapItems), so the
            // region centre must be taken in the map container's local space, not from the
            // region's own anchoredPosition.
            var center = container.InverseTransformPoint(rt.position);
            var layout = MapLayout.Compute(center.x, center.y, rt.sizeDelta.x, rt.sizeDelta.y, containerWidth, containerHeight);
            var tex = sprite.texture;
            var rect = sprite.textureRect;
            // The game maps the whole texture onto the region's slot (sizeDelta = textureSize * 1.5),
            // so the sprite (a sub-rectangle textureRect of the texture) is drawn at textureRect *
            // 1.5 at its position within the texture — NOT centred in the slot. Fitting the sprite
            // into the slot (by aspect, or centred) scaled each region differently and misplaced
            // regions whose textureRect is off-centre, so roads and the river did not meet at
            // region borders.
            double scaleX = tex != null && tex.width > 0 ? rt.sizeDelta.x / tex.width : 1;
            double scaleY = tex != null && tex.height > 0 ? rt.sizeDelta.y / tex.height : 1;
            double spriteX = layout.X + rect.x * scaleX;
            double spriteY = layout.Y + (tex != null ? tex.height - rect.y - rect.height : 0) * scaleY;
            double spriteW = rect.width * scaleX;
            double spriteH = rect.height * scaleY;
            var parent = rt.parent as RectTransform;
            Log?.Invoke($"[MAPDIAG] region={name} go={go.name} activeSelf={go.activeSelf} imageGo={image.gameObject.name} enabled={image.enabled} type={image.type} preserveAspect={image.preserveAspect} sprite={sprite.name} texSize={(tex == null ? "-" : tex.width + "x" + tex.height)} textureRect=({rect.x:0.#},{rect.y:0.#},{rect.width:0.#},{rect.height:0.#}) spriteSize={w}x{h} rt.sizeDelta=({rt.sizeDelta.x:0.#},{rt.sizeDelta.y:0.#}) rt.localScale=({rt.localScale.x:0.#},{rt.localScale.y:0.#}) rt.lossyScale=({rt.lossyScale.x:0.#},{rt.lossyScale.y:0.#}) rt.pivot=({rt.pivot.x:0.#},{rt.pivot.y:0.#}) parent={(parent == null ? "<null>" : parent.name)} parent.localScale={(parent == null ? "-" : $"({parent.localScale.x:0.#},{parent.localScale.y:0.#})")} parent.lossyScale={(parent == null ? "-" : $"({parent.lossyScale.x:0.#},{parent.lossyScale.y:0.#})")} centerInContainer=({center.x:0.#},{center.y:0.#}) layout=({layout.X:0.#},{layout.Y:0.#},{layout.W:0.#},{layout.H:0.#}) spriteRect=({spriteX:0.#},{spriteY:0.#},{spriteW:0.#},{spriteH:0.#}) png={pngW}x{pngH} base64={icon.Length} downscale=x{factor}");
            return new MapRegionAsset(name, icon, spriteX, spriteY, spriteW, spriteH,
                rt.localRotation.eulerAngles.z, rt.localScale.x, rt.localScale.y);
        }
        catch (Exception e) { skipReason = "exception:" + e.GetType().Name; return null; }
    }

    internal static string EncodeBounded(string name, int width, int height, byte[] rgba)
        => EncodeBounded(name, width, height, rgba, out _, out _, out _);

    internal static string EncodeBounded(string name, int width, int height, byte[] rgba, out int outWidth, out int outHeight, out int factor)
    {
        var dataUrl = PngEncoder.DataUrl(width, height, rgba, System.IO.Compression.CompressionLevel.Optimal);
        outWidth = width; outHeight = height; factor = 1;
        Log?.Invoke($"[MAPASSET] {name} {width}x{height} base64={dataUrl.Length}");
        if (dataUrl.Length <= MaxAssetBase64) return dataUrl;
        for (int f = 2; f <= 8; f++)
        {
            var scaled = PixelResampler.Downscale(width, height, rgba, f, out int sw, out int sh);
            var candidate = PngEncoder.DataUrl(sw, sh, scaled, System.IO.Compression.CompressionLevel.Optimal);
            if (candidate.Length <= MaxAssetBase64)
            {
                outWidth = sw; outHeight = sh; factor = f;
                Log?.Invoke($"[MAPASSET] {name} downscaled x{f} -> {sw}x{sh} base64={candidate.Length}");
                return candidate;
            }
        }
        var smallest = PixelResampler.Downscale(width, height, rgba, 8, out int fw, out int fh);
        var fallback = PngEncoder.DataUrl(fw, fh, smallest, System.IO.Compression.CompressionLevel.Optimal);
        outWidth = fw; outHeight = fh; factor = 8;
        Log?.Invoke($"[MAPASSET] {name} downscaled x8 -> {fw}x{fh} base64={fallback.Length}");
        return fallback;
    }

    private static GameObject? GetRegion(MapUserInterface mapUI, string name)
    {
        switch (name)
        {
            case "hallowMid": return mapUI.hallowMid;
            case "hallowWest": return mapUI.hallowWest;
            case "hallowEast": return mapUI.hallowEast;
            case "hallowSouth": return mapUI.hallowSouth;
            case "endlessNorth": return mapUI.endlessNorth;
            case "endlessMid": return mapUI.endlessMid;
            case "endlessSouth": return mapUI.endlessSouth;
            case "clockworkNorth": return mapUI.clockworkNorth;
            case "clockworkMid": return mapUI.clockworkMid;
            case "clockworkSouth": return mapUI.clockworkSouth;
            case "endgameNE": return mapUI.endgameNE;
            case "endgameNW": return mapUI.endgameNW;
            case "endgameSE": return mapUI.endgameSE;
            case "endgameSW": return mapUI.endgameSW;
            case "pwyllNorth": return mapUI.pwyllNorth;
            case "pwyllEast": return mapUI.pwyllEast;
            case "pwyllWest": return mapUI.pwyllWest;
            default: return null;
        }
    }
}
