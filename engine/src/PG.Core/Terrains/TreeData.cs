using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;

namespace PG.Core.Terrains;

/// <summary>Одно дерево: где оно (от объекта, на который посажено), как повёрнуто и во сколько раз больше модели.</summary>
[StructLayout(LayoutKind.Sequential)]
public record struct TreePlace(float X, float Z, float Turn, float Scale);

/// <summary>Лес в файле сцены — одна сжатая строка (editor: core/trees.py).</summary>
public static class TreeData
{
    public const int Most = 100_000;

    public static List<TreePlace> Read(string text)
    {
        try
        {
            using var zip = new ZLibStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress);
            using var raw = new MemoryStream();
            var part = new byte[65536];
            // читается до предела рассыпки: её, поменянную кодом игры, сохранение хранит так же, как лес
            for (int n; (n = zip.Read(part)) > 0 && raw.Length < ScatterRule.Most * Marshal.SizeOf<TreePlace>();)
                raw.Write(part, 0, n);
            var bytes = raw.ToArray();
            int size = Marshal.SizeOf<TreePlace>();
            return [.. MemoryMarshal.Cast<byte, TreePlace>(bytes.AsSpan(0, bytes.Length / size * size)).ToArray().Where(t => float.IsFinite(t.X + t.Z + t.Turn + t.Scale))];
        }
        catch (Exception e) when (e is FormatException or InvalidDataException)
        {
            return [];
        }
    }

    public static string Write(IReadOnlyList<TreePlace> all) => Pack(MemoryMarshal.AsBytes(all.ToArray().AsSpan()));

    /// <summary>Сжать так же, как сжимает редактор.</summary>
    public static string Pack(ReadOnlySpan<byte> bytes)
    {
        using var result = new MemoryStream();
        using (var zip = new ZLibStream(result, CompressionLevel.Fastest)) zip.Write(bytes);
        return Convert.ToBase64String(result.ToArray());
    }

    /// <summary>Вытащить деревья, которые ближе radius. Возвращает, сколько их было.</summary>
    public static int RemoveNear(List<TreePlace> all, Vector2 at, float radius) => all.RemoveAll(t => (new Vector2(t.X, t.Z) - at).LengthSquared() <= radius * radius);
}
