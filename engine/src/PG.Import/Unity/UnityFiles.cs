using System.Collections.Concurrent;
using System.Text.RegularExpressions;

namespace PG.Import.Unity;

/// <summary>
/// Файлы проекта Unity по их номерам (guid): Assets, Packages и скачанные пакеты (Library/PackageCache).
/// Список строится один раз на проект и помнится (<see cref="Of"/>). Python-предшественник: core/unity/unity_files.py.
/// </summary>
public sealed partial class UnityFiles
{
    [GeneratedRegex(@"^guid: (\w+)", RegexOptions.Multiline)]
    private static partial Regex Guid();

    /// <summary>Их номера переводчику не нужны: так список быстрее.</summary>
    private static readonly string[] Skip = [".asmdef", ".dll", ".so", ".md", ".txt", ".json"];

    private static readonly ConcurrentDictionary<string, UnityFiles> known = new();
    private Dictionary<string, string>? files;

    private UnityFiles(string assets)
    {
        Assets = Path.GetFullPath(assets);
        Root = Path.GetDirectoryName(Assets)!;
    }

    /// <summary>Папка Assets проекта Unity.</summary>
    public string Assets { get; }

    /// <summary>Папка самого проекта Unity (над Assets).</summary>
    public string Root { get; }

    /// <summary>Один список на проект Unity: строится раз и помнится.</summary>
    public static UnityFiles Of(string assets) => known.GetOrAdd(Path.GetFullPath(assets), a => new UnityFiles(a));

    /// <summary>Папка Assets проекта Unity, в котором лежит файл; null — файл не из проекта Unity.</summary>
    public static string? AssetsAround(string path)
    {
        for (var folder = Path.GetDirectoryName(Path.GetFullPath(path)); folder is not null; folder = Path.GetDirectoryName(folder))
            if (Path.GetFileName(folder) == "Assets") return folder;
        return null;
    }

    /// <summary>Файл по номеру; null — нет такого.</summary>
    public string? Find(string guid)
    {
        files ??= Scan();
        return files.GetValueOrDefault(guid);
    }

    private Dictionary<string, string> Scan()
    {
        var result = new Dictionary<string, string>();
        string[] places = [Assets, Path.Combine(Root, "Packages"), Path.Combine(Root, "Library", "PackageCache")];
        foreach (var place in places.Where(Directory.Exists))
            foreach (var meta in Directory.EnumerateFiles(place, "*.meta", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
            {
                var file = meta[..^".meta".Length];
                if (Skip.Contains(Path.GetExtension(file).ToLowerInvariant())) continue;
                if (HiddenFromUnity(Path.GetRelativePath(place, file))) continue;
                string head;
                try
                {
                    using var reader = new StreamReader(meta);
                    var buffer = new char[300];
                    head = new string(buffer, 0, reader.ReadBlock(buffer, 0, buffer.Length));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    continue;
                }
                if (Guid().Match(head) is { Success: true } found)
                    result.TryAdd(found.Groups[1].Value, file);     // свой файл в Assets важнее копии в пакете: места идут по порядку
            }
        return result;
    }

    /// <summary>
    /// Папки, которые Unity не читает: «Samples~», «Documentation~» и скрытые «.имя». В Samples~ пакета лежит исходник
    /// образца с тем же guid, что у импортированной копии в Assets/Samples, — брать надо копию.
    /// </summary>
    private static bool HiddenFromUnity(string relative)
    {
        var folders = Path.GetDirectoryName(relative)?.Split(Path.DirectorySeparatorChar) ?? [];
        return folders.Any(folder => folder.EndsWith('~') || folder.StartsWith('.'));
    }

    /// <summary>Путь внутри нашего проекта: Assets/… → …, пакеты — в Packages/&lt;имя&gt;/…, остальное — Other/имя.</summary>
    public string Relative(string path)
    {
        path = Path.GetFullPath(path);
        if (Inside(path, Assets) is { } own) return own;
        foreach (var place in new[] { Path.Combine(Root, "Library", "PackageCache"), Path.Combine(Root, "Packages") })
            if (Inside(path, place) is { } inside)
            {
                var parts = inside.Split('/');
                return "Packages/" + string.Join('/', [parts[0].Split('@')[0], .. parts[1..]]);
            }
        return "Other/" + Path.GetFileName(path);
    }

    private static string? Inside(string path, string folder)
    {
        var relative = Path.GetRelativePath(folder, path);
        return relative.StartsWith("..", StringComparison.Ordinal) || Path.IsPathRooted(relative) ? null : relative.Replace('\\', '/');
    }
}
