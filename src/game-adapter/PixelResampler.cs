using System;

namespace DreadDelusionCompanion.GameAdapter;

/// <summary>
/// Box-filter downscale for RGBA byte buffers. Used only as a fallback when a region's PNG
/// data URL would exceed the transport line limit.
/// </summary>
internal static class PixelResampler
{
    public static byte[] Downscale(int width, int height, byte[] rgba, int factor, out int newWidth, out int newHeight)
    {
        if (factor < 1) factor = 1;
        newWidth = Math.Max(1, width / factor);
        newHeight = Math.Max(1, height / factor);
        var result = new byte[newWidth * newHeight * 4];
        for (int y = 0; y < newHeight; y++)
            for (int x = 0; x < newWidth; x++)
            {
                int r = 0, g = 0, b = 0, a = 0, count = 0;
                for (int dy = 0; dy < factor; dy++)
                    for (int dx = 0; dx < factor; dx++)
                    {
                        int sx = x * factor + dx, sy = y * factor + dy;
                        if (sx >= width || sy >= height) continue;
                        int o = (sy * width + sx) * 4;
                        r += rgba[o];
                        g += rgba[o + 1];
                        b += rgba[o + 2];
                        a += rgba[o + 3];
                        count++;
                    }
                int dst = (y * newWidth + x) * 4;
                result[dst] = (byte)(r / count);
                result[dst + 1] = (byte)(g / count);
                result[dst + 2] = (byte)(b / count);
                result[dst + 3] = (byte)(a / count);
            }
        return result;
    }
}
