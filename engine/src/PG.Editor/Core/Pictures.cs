using PG.Import;

namespace PG.Editor.Core;

/// <summary>
/// Картинки для «Свойств» и земли (перенос с editor core/assets/texture_info.py и core/land/heightmaps.py): что за картинка
/// и какой она будет в игре; карта высот из PNG или RAW и обратно. Читает PG.Import (StbImageSharp, LibTiff.NET).
/// </summary>
public static class EditorPictures
{
    /// <summary>{ширина, высота, вес файла, есть ли прозрачность}; не картинка — null.</summary>
    public static (int Width, int Height, long Bytes, bool Alpha)? Info(string path)
    {
        var p = Pictures.Read(path);
        return p is null ? null : (p.Width, p.Height, new FileInfo(path).Length, p.HasAlpha);
    }

    /// <summary>Размер в игре: как TextureLoader — пополам, пока большая сторона больше MaxSize.</summary>
    public static (int, int) InGame(int width, int height, int maxSize)
    {
        while (Math.Max(width, height) > maxSize && Math.Max(width, height) > 1) (width, height) = (Math.Max(1, width / 2), Math.Max(1, height / 2));
        return (width, height);
    }

    /// <summary>Строка под превью: «1024 × 512 · 340 KB · alpha · → 256 × 128».</summary>
    public static string Line((int Width, int Height, long Bytes, bool Alpha) found, int maxSize)
    {
        var parts = new List<string> { $"{found.Width} × {found.Height}", $"{Math.Max(1, found.Bytes / 1024)} KB" };
        if (found.Alpha) parts.Add("alpha");
        var shown = InGame(found.Width, found.Height, maxSize);
        if (shown != (found.Width, found.Height)) parts.Add($"→ {shown.Item1} × {shown.Item2}");
        return string.Join(" · ", parts);
    }

    // --- карты высот ----------------------------------------------------------------------------------
    /// <summary>Числа 0…1 по рядам от ближнего края (−Z) к дальнему: RAW — 16 бит, младший байт первым; PNG — сверху дальний край.</summary>
    private static (double[,] Levels, int Rows, int Cols) Levels(string path)
    {
        var suffix = Path.GetExtension(path).ToLowerInvariant();
        if (suffix is ".raw" or ".r16")
        {
            var bytes = File.ReadAllBytes(path);
            int count = bytes.Length / 2, side = (int)Math.Round(Math.Sqrt(count));
            if (side < 2 || side * side != count) throw new FormatException(path);
            var levels = new double[side, side];
            for (int i = 0; i < count; i++) levels[i / side, i % side] = BitConverter.ToUInt16(bytes, i * 2) / 65535.0;
            return (levels, side, side);
        }
        var p = Pictures.Read(path) ?? throw new FormatException(path);
        if (p.Width < 2 || p.Height < 2) throw new FormatException(path);
        var grey = new double[p.Height, p.Width];
        for (int y = 0; y < p.Height; y++)
            for (int x = 0; x < p.Width; x++)
            {
                int at = (y * p.Width + x) * 4;
                grey[p.Height - 1 - y, x] = (p.Rgba[at] * .299 + p.Rgba[at + 1] * .587 + p.Rgba[at + 2] * .114) / 255.0;      // верх картинки — дальний край
            }
        return (grey, p.Height, p.Width);
    }

    /// <summary>Высоты side × side (метры, по рядам) из файла: чёрное — low, белое — high; неквадратная картинка растягивается.</summary>
    public static float[] ReadHeightmap(string path, int side, double low, double high)
    {
        var (levels, rows, cols) = Levels(path);
        var result = new float[side * side];
        for (int r = 0; r < side; r++)
            for (int c = 0; c < side; c++)
            {
                double y = r * (rows - 1.0) / (side - 1), x = c * (cols - 1.0) / (side - 1);
                int y0 = Math.Min((int)y, rows - 2), x0 = Math.Min((int)x, cols - 2);
                double fy = y - y0, fx = x - x0;
                double v = levels[y0, x0] * (1 - fx) * (1 - fy) + levels[y0, x0 + 1] * fx * (1 - fy) + levels[y0 + 1, x0] * (1 - fx) * fy + levels[y0 + 1, x0 + 1] * fx * fy;
                result[r * side + c] = (float)(low + v * (high - low));
            }
        return result;
    }

    /// <summary>Записать высоты в RAW (16 бит); возвращает (low, high) — какие метры стали чёрным и белым.</summary>
    public static (double Low, double High) WriteHeightmap(string path, float[] heights)
    {
        double low = heights.Min(), high = heights.Max(), span = high > low ? high - low : 1;
        var bytes = new byte[heights.Length * 2];
        for (int i = 0; i < heights.Length; i++)
            BitConverter.TryWriteBytes(bytes.AsSpan(i * 2), (ushort)Math.Round((heights[i] - low) / span * 65535, MidpointRounding.ToEven));
        File.WriteAllBytes(path, bytes);
        return (low, high);
    }
}
