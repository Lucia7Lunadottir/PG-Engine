using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;

namespace PG.Core.Terrains;

/// <summary>
/// Одно дерево: где оно (от объекта, на который посажено), как повёрнуто, во сколько раз больше модели
/// и какое оно — номер строки в списке Kinds компонента Trees (0 — первая).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public record struct TreePlace(float X, float Z, float Turn, float Scale, float Kind = 0)
{
    /// <summary>Номер вида дерева.</summary>
    public readonly int KindIndex => Math.Max(0, (int)Kind);
}

/// <summary>
/// Лес в файле сцены — одна сжатая строка (editor: core/land/trees.py). Новая строка начинается с «2:» — в ней у дерева
/// пять чисел (с видом); старая, без него, — четыре, и все деревья в ней первого вида.
/// </summary>
public static class TreeData
{
    public const int Most = 100_000;

    /// <summary>Начало строки нового вида: деревья с номером вида.</summary>
    public const string Version = "2:";

    public static List<TreePlace> Read(string text)
    {
        bool kinds = text.StartsWith(Version, StringComparison.Ordinal);
        if (kinds) text = text[Version.Length..];
        int columns = kinds ? 5 : 4;
        try
        {
            using var zip = new ZLibStream(new MemoryStream(Convert.FromBase64String(text)), CompressionMode.Decompress);
            using var raw = new MemoryStream();
            var part = new byte[65536];
            // читается до предела рассыпки: её, поменянную кодом игры, сохранение хранит так же, как лес
            for (int n; (n = zip.Read(part)) > 0 && raw.Length < ScatterRule.Most * Marshal.SizeOf<TreePlace>();)
                raw.Write(part, 0, n);
            var numbers = MemoryMarshal.Cast<byte, float>(raw.ToArray().AsSpan());
            List<TreePlace> all = [];
            for (int i = 0; i + columns <= numbers.Length; i += columns)
            {
                var tree = new TreePlace(numbers[i], numbers[i + 1], numbers[i + 2], numbers[i + 3], kinds ? numbers[i + 4] : 0);
                if (float.IsFinite(tree.X + tree.Z + tree.Turn + tree.Scale + tree.Kind)) all.Add(tree);
            }
            return all;
        }
        catch (Exception e) when (e is FormatException or InvalidDataException)
        {
            return [];
        }
    }

    public static string Write(IReadOnlyList<TreePlace> all) => Version + Pack(MemoryMarshal.AsBytes(all.ToArray().AsSpan()));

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
