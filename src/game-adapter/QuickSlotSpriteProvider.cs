using System.Collections.Generic;
using UnityEngine;

namespace DreadDelusionCompanion.GameAdapter;

internal sealed class QuickSlotSpriteProvider
{
    private const int MaxEntries = 64;
    private readonly Dictionary<SpriteCacheKey, LinkedListNode<(SpriteCacheKey Key, string DataUrl)>> _cache = new();
    private readonly LinkedList<(SpriteCacheKey Key, string DataUrl)> _lru = new();

    public void Clear() { _cache.Clear(); _lru.Clear(); }

    public string? TryGetDataUrl(ItemInstance item)
    {
        try { return TryGetDataUrl(item.ReturnItemSprite()); }
        catch { return null; }
    }

    /// <summary>
    /// Encodes an arbitrary sprite (equipped item icon, UI slot icon or null placeholder) through
    /// the same LRU cache as item icons. Returns <c>null</c> for a missing or unreadable sprite.
    /// </summary>
    public string? TryGetDataUrl(Sprite? sprite)
    {
        try
        {
            if (sprite == null || sprite.packed && sprite.packingRotation != SpritePackingRotation.None) return null;
            var texture = sprite.texture;
            var rect = sprite.textureRect;
            int x = (int)rect.x, y = (int)rect.y, width = (int)rect.width, height = (int)rect.height;
            if (texture == null || width <= 0 || height <= 0 || x < 0 || y < 0 || x + width > texture.width || y + height > texture.height || width > 128 || height > 128) return null;
            var key = new SpriteCacheKey(sprite.GetInstanceID(), texture.GetInstanceID(), texture.updateCount, x, y, width, height);
            if (_cache.TryGetValue(key, out var node)) { _lru.Remove(node); _lru.AddFirst(node); return node.Value.DataUrl; }
            var rgba = SpritePixelReader.TryRead(sprite, out width, out height);
            if (rgba == null) return null;
            var dataUrl = PngEncoder.DataUrl(width, height, rgba);
            var newNode = new LinkedListNode<(SpriteCacheKey, string)>((key, dataUrl));
            _lru.AddFirst(newNode); _cache[key] = newNode;
            if (_cache.Count > MaxEntries) { var last = _lru.Last!; _cache.Remove(last.Value.Key); _lru.RemoveLast(); }
            return dataUrl;
        }
        catch { return null; }
    }
}

internal readonly record struct SpriteCacheKey(int SpriteId, int TextureId, uint TextureUpdateCount, int X, int Y, int Width, int Height);
