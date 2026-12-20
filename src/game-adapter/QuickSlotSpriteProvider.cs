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
        try
        {
            var sprite = item.ReturnItemSprite();
            if (sprite == null || sprite.packed && sprite.packingRotation != SpritePackingRotation.None) return null;
            var texture = sprite.texture;
            var rect = sprite.textureRect;
            int x = (int)rect.x, y = (int)rect.y, width = (int)rect.width, height = (int)rect.height;
            if (texture == null || width <= 0 || height <= 0 || x < 0 || y < 0 || x + width > texture.width || y + height > texture.height || width > 128 || height > 128) return null;
            var key = new SpriteCacheKey(sprite.GetInstanceID(), texture.GetInstanceID(), texture.updateCount, x, y, width, height);
            if (_cache.TryGetValue(key, out var node)) { _lru.Remove(node); _lru.AddFirst(node); return node.Value.DataUrl; }
            var previous = RenderTexture.active;
            var copy = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
            var readable = new Texture2D(width, height, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(texture, copy); RenderTexture.active = copy;
                readable.ReadPixels(new Rect(x, y, width, height), 0, 0); readable.Apply();
                var pixels = readable.GetPixels32();
                var rgba = new byte[width * height * 4];
                for (int row = 0; row < height; row++)
                    for (int col = 0; col < width; col++)
                    {
                        var pixel = pixels[(height - 1 - row) * width + col];
                        int offset = (row * width + col) * 4;
                        rgba[offset] = pixel.r; rgba[offset + 1] = pixel.g; rgba[offset + 2] = pixel.b; rgba[offset + 3] = pixel.a;
                    }
                var dataUrl = PngEncoder.DataUrl(width, height, rgba);
                var newNode = new LinkedListNode<(SpriteCacheKey, string)>((key, dataUrl));
                _lru.AddFirst(newNode); _cache[key] = newNode;
                if (_cache.Count > MaxEntries) { var last = _lru.Last!; _cache.Remove(last.Value.Key); _lru.RemoveLast(); }
                return dataUrl;
            }
            finally { RenderTexture.active = previous; UnityEngine.Object.Destroy(readable); RenderTexture.ReleaseTemporary(copy); }
        }
        catch { return null; }
    }
}

internal readonly record struct SpriteCacheKey(int SpriteId, int TextureId, uint TextureUpdateCount, int X, int Y, int Width, int Height);
