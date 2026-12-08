using System.Text.Json;
using PG.Core;

namespace PG.EditorHost;

/// <summary>
/// Складывает файлы игры в зашифрованный пакет. Зовёт сборщик редактора; что и куда — одной строкой через stdin, чтобы ключ не было видно в списке программ:
/// {"key": "…", "out": "Game.pgpack", "files": [["Assets/a.png", "/полный/путь"], …]}.
/// </summary>
public static class PackCommand
{
    public static int Run(TextReader input)
    {
        using var json = JsonDocument.Parse(input.ReadLine() ?? "{}");
        var all = json.RootElement;
        var files = all.GetProperty("files").EnumerateArray().Select(f => (f[0].GetString()!, f[1].GetString()!)).ToList();
        GamePack.Write(all.GetProperty("out").GetString()!, Convert.FromHexString(all.GetProperty("key").GetString()!), files.Select(f => (f.Item1, File.ReadAllBytes(f.Item2))));
        return 0;
    }
}
