using System.IO.Compression;
using System.Text;

namespace DreadDelusionCompanion.GameAdapter;

internal static class PngEncoder
{
    public static string DataUrl(int width, int height, byte[] rgba) => DataUrl(width, height, rgba, CompressionLevel.Fastest);

    public static string DataUrl(int width, int height, byte[] rgba, CompressionLevel level)
    {
        using var output = new MemoryStream();
        output.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
        Chunk(output, "IHDR", Header(width, height));
        using var raw = new MemoryStream();
        for (int row = 0; row < height; row++) { raw.WriteByte(0); raw.Write(rgba, row * width * 4, width * 4); }
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, level, true)) raw.WriteTo(zlib);
        Chunk(output, "IDAT", compressed.ToArray()); Chunk(output, "IEND", Array.Empty<byte>());
        return "data:image/png;base64," + Convert.ToBase64String(output.ToArray());
    }

    private static byte[] Header(int width, int height) => new byte[] { 0, 0, 0, 13, (byte)(width >> 24), (byte)(width >> 16), (byte)(width >> 8), (byte)width, (byte)(height >> 24), (byte)(height >> 16), (byte)(height >> 8), (byte)height, 8, 6, 0, 0, 0 }[4..];
    private static void Chunk(Stream output, string type, byte[] data) { var bytes = Encoding.ASCII.GetBytes(type); WriteInt(output, data.Length); output.Write(bytes); output.Write(data); WriteInt(output, unchecked((int)Crc(bytes, data))); }
    private static void WriteInt(Stream s, int value) { s.WriteByte((byte)(value >> 24)); s.WriteByte((byte)(value >> 16)); s.WriteByte((byte)(value >> 8)); s.WriteByte((byte)value); }
    private static uint Crc(byte[] type, byte[] data) { uint crc = 0xffffffff; foreach (var b in type.Concat(data)) { crc ^= b; for (int i = 0; i < 8; i++) crc = (crc >> 1) ^ (0xedb88320 & (uint)-(int)(crc & 1)); } return ~crc; }
}
