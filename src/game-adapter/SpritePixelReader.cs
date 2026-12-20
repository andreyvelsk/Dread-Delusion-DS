using UnityEngine;

namespace DreadDelusionCompanion.GameAdapter;

/// <summary>
/// Shared sprite pixel extraction: copies the sprite's texture into a temporary
/// <see cref="RenderTexture"/>, reads the <c>textureRect</c> sub-rectangle and returns the
/// pixels as top-down RGBA bytes. Used by both the quick-slot icon provider and the map
/// region provider.
/// </summary>
internal static class SpritePixelReader
{
    public static byte[]? TryRead(Sprite sprite, out int width, out int height)
    {
        width = 0;
        height = 0;
        try
        {
            var texture = sprite.texture;
            var rect = sprite.textureRect;
            int x = (int)rect.x, y = (int)rect.y, w = (int)rect.width, h = (int)rect.height;
            if (texture == null || w <= 0 || h <= 0 || x < 0 || y < 0 || x + w > texture.width || y + h > texture.height) return null;
            var previous = RenderTexture.active;
            var copy = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32);
            var readable = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try
            {
                Graphics.Blit(texture, copy);
                RenderTexture.active = copy;
                readable.ReadPixels(new Rect(x, y, w, h), 0, 0);
                readable.Apply();
                var pixels = readable.GetPixels32();
                var rgba = new byte[w * h * 4];
                for (int row = 0; row < h; row++)
                    for (int col = 0; col < w; col++)
                    {
                        var pixel = pixels[(h - 1 - row) * w + col];
                        int offset = (row * w + col) * 4;
                        rgba[offset] = pixel.r;
                        rgba[offset + 1] = pixel.g;
                        rgba[offset + 2] = pixel.b;
                        rgba[offset + 3] = pixel.a;
                    }
                width = w;
                height = h;
                return rgba;
            }
            finally
            {
                RenderTexture.active = previous;
                UnityEngine.Object.Destroy(readable);
                RenderTexture.ReleaseTemporary(copy);
            }
        }
        catch { return null; }
    }
}
