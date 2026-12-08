namespace PG.Core;

/// <summary>
/// Файлы игры. В редакторе — обычная папка, в собранной игре — зашифрованный пакет, но читаются одинаково и по тем же путям.
/// Всё, что движок читает из проекта, идёт через этот класс, иначе в сборке файла не окажется.
/// </summary>
public static class GameFiles
{
    private static GamePack? pack;
    private static string root = "", inside = "";

    /// <summary>folder — по каким путям игра будет искать; prefix — где это в пакете.</summary>
    public static void Mount(GamePack? packed, string folder = "", string prefix = "")
    {
        (pack, inside) = (packed, prefix);
        root = folder.Length == 0 ? "" : Path.GetFullPath(folder) + Path.DirectorySeparatorChar;
    }

    /// <summary>Имя в пакете; null — это обычный файл на диске.</summary>
    private static string? Packed(string path)
    {
        if (pack is null) return null;
        var full = Path.GetFullPath(path);
        return full.StartsWith(root, StringComparison.Ordinal) ? inside + full[root.Length..].Replace('\\', '/') : null;
    }

    /// <summary>Лежит ли файл в пакете: тогда по пути на диске его не открыть.</summary>
    public static bool IsPacked(string path) => Packed(path) is { } name && pack!.Has(name);

    public static bool Exists(string path) => Packed(path) is { } name ? pack!.Has(name) : File.Exists(path);

    public static byte[] ReadAllBytes(string path) => Packed(path) is { } name ? pack!.Read(name) : File.ReadAllBytes(path);

    public static string ReadAllText(string path)
    {
        if (Packed(path) is null) return File.ReadAllText(path);
        using var reader = new StreamReader(new MemoryStream(ReadAllBytes(path)));
        return reader.ReadToEnd();
    }

    public static IEnumerable<string> ReadLines(string path) => Packed(path) is null ? File.ReadLines(path) : ReadAllText(path).Split('\n').Select(l => l.TrimEnd('\r'));

    public static Stream OpenRead(string path) => Packed(path) is null ? File.OpenRead(path) : new MemoryStream(ReadAllBytes(path));

    public static long Size(string path) => Packed(path) is { } name ? pack!.Size(name) : new FileInfo(path).Length;

    public static DateTime Time(string path) => Packed(path) is null ? File.GetLastWriteTimeUtc(path) : default;

    /// <summary>Все файлы папки, вместе с вложенными, кроме скрытых.</summary>
    public static IEnumerable<string> All(string folder)
    {
        if (pack is not null && Path.GetFullPath(folder) + Path.DirectorySeparatorChar is var full && full.StartsWith(root, StringComparison.Ordinal))
        {
            var start = inside + full[root.Length..].Replace('\\', '/');
            return pack.Names.Where(n => n.StartsWith(start, StringComparison.Ordinal)).Select(n => Path.Combine(root, n[inside.Length..]));
        }
        return Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System }) : [];
    }
}
