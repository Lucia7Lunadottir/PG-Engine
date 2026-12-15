using System.IO.Compression;
using StbImageSharp;

namespace PG.Import;

/// <summary>Картинка RGBA по 4 байта на точку. HasAlpha — в самом файле есть прозрачность (канал альфа).</summary>
public sealed record Picture(int Width, int Height, byte[] Rgba, bool HasAlpha);

/// <summary>Картинки при переносе: прочитать (StbImageSharp — как движок), записать PNG, вырезать чёрный фон.</summary>
public static class Pictures
{
    /// <summary>null — не картинка или не читается.</summary>
    public static Picture? Read(string path)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            var info = ImageInfo.FromStream(new MemoryStream(bytes));
            var image = ImageResult.FromMemory(bytes, ColorComponents.RedGreenBlueAlpha);
            return new Picture(image.Width, image.Height, image.Data, info?.ColorComponents is ColorComponents.RedGreenBlueAlpha or ColorComponents.GreyAlpha);
        }
        catch (Exception e) when (e is IOException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {
            return Other(path);
        }
    }

    /// <summary>То, чего StbImageSharp не читает (TIFF у частиц Unity), — через ImageSharp.</summary>
    private static Picture? Other(string path)
    {
        try
        {
            using var image = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(path);
            var rgba = new byte[image.Width * image.Height * 4];
            image.CopyPixelDataTo(rgba);
            bool alpha = false;                     // TIFF не всегда говорит, есть ли в нём прозрачность: смотрим на сами точки
            for (int i = 3; i < rgba.Length && !alpha; i += 4) alpha = rgba[i] < 255;
            return new Picture(image.Width, image.Height, rgba, alpha);
        }
        catch (Exception e) when (e is IOException or SixLabors.ImageSharp.ImageFormatException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Прозрачна ли где-то (как в редакторе: картинка 16 × 16, где-то альфа ниже 250). Без канала альфа — нет;
    /// не читается — да (с ней ничего не сделать).
    /// </summary>
    public static bool Transparent(string path)
    {
        if (Read(path) is not { } p) return true;
        if (!p.HasAlpha) return false;
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                int sx = Math.Min(p.Width - 1, (int)((x + .5) * p.Width / 16)), sy = Math.Min(p.Height - 1, (int)((y + .5) * p.Height / 16));     // середины клеток, как Qt
                if (p.Rgba[(sy * p.Width + sx) * 4 + 3] < 250) return true;
            }
        return false;
    }

    /// <summary>Прозрачность — по яркости; цвет становится в полную силу, чтобы края не темнели.</summary>
    public static Picture CutBlack(Picture p)
    {
        var rgba = (byte[])p.Rgba.Clone();
        for (int i = 0; i < rgba.Length; i += 4)
        {
            int bright = Math.Max(rgba[i], Math.Max(rgba[i + 1], rgba[i + 2]));
            for (int c = 0; c < 3; c++) rgba[i + c] = (byte)Math.Min(255, (int)(rgba[i + c] * 255.0 / Math.Max(bright, 1)));
            rgba[i + 3] = (byte)bright;
        }
        return p with { Rgba = rgba, HasAlpha = true };
    }

    /// <summary>Записать PNG (8 бит, RGBA).</summary>
    public static void WritePng(string path, Picture p)
    {
        using var raw = new MemoryStream();
        using (var zip = new ZLibStream(raw, CompressionLevel.Optimal, leaveOpen: true))
            for (int y = 0; y < p.Height; y++)
            {
                zip.WriteByte(0);
                zip.Write(p.Rgba, y * p.Width * 4, p.Width * 4);
            }
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var file = File.Create(path);
        file.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        var head = new byte[13];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(head, p.Width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(head.AsSpan(4), p.Height);
        (head[8], head[9]) = (8, 6);
        Chunk(file, "IHDR", head);
        Chunk(file, "IDAT", raw.ToArray());
        Chunk(file, "IEND", []);
    }

    private static void Chunk(Stream to, string kind, byte[] data)
    {
        var size = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(size, data.Length);
        to.Write(size);
        var named = System.Text.Encoding.ASCII.GetBytes(kind).Concat(data).ToArray();
        to.Write(named);
        var crc = new byte[4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(crc, System.IO.Hashing.Crc32.HashToUInt32(named));
        to.Write(crc);
    }
}
