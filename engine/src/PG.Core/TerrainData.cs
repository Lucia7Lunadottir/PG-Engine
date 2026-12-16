using System.IO.Compression;

namespace PG.Core;

/// <summary>Сетки ландшафта. В файле они лежат сжатой строкой (editor: core/terrain.py).</summary>
public static class TerrainData
{
    public const int Resolution = 129;
    /// <summary>Сколько слоёв краски бывает у земли. В файле они лежат двумя полями: Paint — слои 1–4, Paint2 — 5–8.</summary>
    public const int Layers = 8;

    /// <summary>Слоёв в одном поле краски.</summary>
    public const int PerField = 4;
    public static readonly int[] Sides = [129, 257, 513, 1025];         // какие размеры земли бывают (и в редакторе: TerrainLayers)

    /// <summary>Сколько точек по стороне выбрано в «Свойствах».</summary>
    public static int Side(ComponentReader c) => int.TryParse(c.Text("Resolution", ""), out int side) && Sides.Contains(side) ? side : Resolution;

    public static float[] Heights(string text, int side = Resolution)
    {
        if (Unpack(text, sizeof(float)) is not { } bytes) return new float[side * side];
        var heights = new float[bytes.Length / sizeof(float)];
        Buffer.BlockCopy(bytes, 0, heights, 0, bytes.Length);
        return Array.TrueForAll(heights, float.IsFinite) ? Fit(heights, 1, side, v => v) : new float[side * side];
    }

    /// <summary>Одно поле краски, по четыре доли на точку. Пустое Paint — всё первым слоем, пустое Paint2 — нули.</summary>
    public static byte[] Paint(string text, int side = Resolution, bool first = true)
    {
        if (Unpack(text, PerField) is { } paint) return Fit(paint, PerField, side, v => (byte)MathF.Round(v));
        paint = new byte[side * side * PerField];
        if (first)
            for (int i = 0; i < paint.Length; i += PerField) paint[i] = 255;
        return paint;
    }

    /// <summary>Доли всех восьми слоёв подряд для каждой точки: Paint и Paint2 вместе.</summary>
    public static byte[] Weights(ComponentReader c, int side) => Join(Paint(c.Text("Paint", ""), side), Paint(c.Text("Paint2", ""), side, first: false));

    public static byte[] Join(byte[] low, byte[] high)
    {
        var all = new byte[low.Length * 2];
        for (int i = 0, n = low.Length / PerField; i < n; i++)
        {
            low.AsSpan(i * PerField, PerField).CopyTo(all.AsSpan(i * Layers));
            high.AsSpan(i * PerField, PerField).CopyTo(all.AsSpan(i * Layers + PerField));
        }
        return all;
    }

    /// <summary>Обратно на два поля: слои 1–4 и 5–8.</summary>
    public static (byte[] Low, byte[] High) Split(byte[] all)
    {
        var (low, high) = (new byte[all.Length / 2], new byte[all.Length / 2]);
        for (int i = 0, n = all.Length / Layers; i < n; i++)
        {
            all.AsSpan(i * Layers, PerField).CopyTo(low.AsSpan(i * PerField));
            all.AsSpan(i * Layers + PerField, PerField).CopyTo(high.AsSpan(i * PerField));
        }
        return (low, high);
    }

    /// <summary>Сетка другого размера: точность в «Свойствах» поменяли, а форма земли остаётся.</summary>
    private static T[] Fit<T>(T[] from, int width, int side, Func<float, T> make) where T : struct, IConvertible
    {
        int old = (int)Math.Sqrt(from.Length / width);
        if (old == side) return from;
        var result = new T[side * side * width];
        float k = (old - 1f) / (side - 1);
        Parallel.For(0, side, z =>
        {
            int iz = Math.Min((int)(z * k), old - 2);
            for (int x = 0; x < side; x++)
            {
                int ix = Math.Min((int)(x * k), old - 2);
                float fx = x * k - ix, fz = z * k - iz;
                for (int n = 0; n < width; n++)
                {
                    float At(int ax, int az) => from[(az * old + ax) * width + n].ToSingle(null);
                    float top = At(ix, iz) * (1 - fx) + At(ix + 1, iz) * fx, low = At(ix, iz + 1) * (1 - fx) + At(ix + 1, iz + 1) * fx;
                    result[(z * side + x) * width + n] = make(top * (1 - fz) + low * fz);
                }
            }
        });
        return result;
    }

    /// <summary>Сколько рядов сетки в одной полосе строки (editor: core/terrain.py, BAND).</summary>
    public const int BandRows = 64;

    /// <summary>Полосы строки нового вида; null — строка старая, одним куском.</summary>
    public static string[]? Bands(string text) => text.StartsWith("2:", StringComparison.Ordinal) ? text[2..].Split(',') : null;

    /// <summary>Распаковать полосу прямо в готовое место, без новых массивов. false — полоса испорчена или другого размера.</summary>
    public static bool Fill(string band, Span<byte> into)
    {
        try
        {
            using var zip = new ZLibStream(new MemoryStream(Convert.FromBase64String(band)), CompressionMode.Decompress);
            if (zip.ReadAtLeast(into, into.Length, throwOnEndOfStream: false) != into.Length) return false;
            Span<byte> more = stackalloc byte[1];
            return zip.Read(more) == 0;
        }
        catch (Exception e) when (e is FormatException or InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Квадратная сетка знакомого размера или null, если строка пустая либо испорчена. Полосы распаковываются на всех ядрах.</summary>
    private static byte[]? Unpack(string text, int perPoint)
    {
        var parts = text.StartsWith("2:", StringComparison.Ordinal) ? text[2..].Split(',') : [text];
        var bands = new byte[parts.Length][];
        Parallel.For(0, parts.Length, i => bands[i] = Band(parts[i], Sides[^1] * Sides[^1] * perPoint));
        int size = bands.Sum(b => b.Length);
        return Sides.Any(s => s * s * perPoint == size) ? Joined(bands, size) : null;
    }

    private static byte[] Joined(byte[][] bands, int size)
    {
        var result = new byte[size];
        int at = 0;
        foreach (var band in bands) { band.CopyTo(result, at); at += band.Length; }
        return result;
    }

    /// <summary>Пусто, если полоса испорчена.</summary>
    private static byte[] Band(string text, int limit)
    {
        try
        {
            using var zip = new ZLibStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress);
            using var result = new MemoryStream();
            var part = new byte[81920];
            for (int n; (n = zip.Read(part)) > 0 && result.Length <= limit;) result.Write(part, 0, n);
            return result.ToArray();
        }
        catch (Exception e) when (e is FormatException or InvalidDataException)
        {
            return [];
        }
    }
}
