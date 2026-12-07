using System.IO.Compression;

namespace PG.Core;

/// <summary>Сетки ландшафта. В файле они лежат сжатой строкой (editor: core/terrain.py).</summary>
public static class TerrainData
{
    public const int Resolution = 129;
    public const int Layers = 4;

    public static float[] Heights(string text)
    {
        var heights = new float[Resolution * Resolution];
        var bytes = Unpack(text, heights.Length * sizeof(float));
        if (bytes is null) return heights;
        Buffer.BlockCopy(bytes, 0, heights, 0, bytes.Length);
        return Array.TrueForAll(heights, float.IsFinite) ? heights : new float[heights.Length];
    }

    public static byte[] Paint(string text)
    {
        var paint = Unpack(text, Resolution * Resolution * Layers);
        if (paint is not null) return paint;
        paint = new byte[Resolution * Resolution * Layers];
        for (int i = 0; i < paint.Length; i += Layers) paint[i] = 255;
        return paint;
    }

    /// <summary>Ровно size байт или null, если строка пустая либо испорчена.</summary>
    private static byte[]? Unpack(string text, int size)
    {
        try
        {
            using var zip = new ZLibStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress);
            var result = new byte[size];
            return zip.ReadAtLeast(result, size, throwOnEndOfStream: false) == size && zip.ReadByte() < 0 ? result : null;
        }
        catch (Exception e) when (e is FormatException or InvalidDataException)
        {
            return null;
        }
    }
}
