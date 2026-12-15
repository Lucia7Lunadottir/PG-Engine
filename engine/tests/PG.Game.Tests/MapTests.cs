using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace PG.Game.Tests;

/// <summary>
/// Карта движка (docs/map) не устаревает: каждый файл части записан в её карте, и в карте нет файлов, которых уже нет.
/// Две папки описаны целиком, а не по файлу: Components (описания компонентов для «Свойств») и Logic/Nodes (узлы «Логики»).
/// </summary>
public sealed class MapTests
{
    /// <summary>Папки, которые карта описывает целиком: файлы в них однотипные, их десятки.</summary>
    private static readonly string[] WholeFolders = ["Components", "Logic/Nodes"];

    private static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../.."));

    private static string Part => Path.Combine(Root(), "engine/src/PG.Game");

    private static string Map => File.ReadAllText(Path.Combine(Root(), "docs/map/PG.Game.md"));

    /// <summary>Файлы части, которые карта должна назвать поимённо.</summary>
    private static List<string> Files() =>
        [.. Directory.EnumerateFiles(Part, "*.cs", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(Part, path).Replace('\\', '/'))
            .Where(path => !path.StartsWith("obj/") && !path.StartsWith("bin/"))
            .Where(path => !WholeFolders.Any(folder => path.StartsWith(folder + "/")))];

    [Fact]
    public void EveryFileIsOnTheMap()
    {
        var files = Files();
        Assert.True(files.Count > 50, "исходники PG.Game не найдены");         // иначе тест молчал бы, ничего не проверив
        var named = Regex.Matches(Map, @"`([A-Za-z.]+\.cs)`").Select(m => m.Groups[1].Value).ToHashSet();
        var missing = files.Where(path => !named.Contains(Path.GetFileName(path))).ToList();
        Assert.True(missing.Count == 0, $"нет в docs/map/PG.Game.md: {string.Join(", ", missing)}");
    }

    [Fact]
    public void MapNamesNoGoneFiles()
    {
        var present = Directory.EnumerateFiles(Part, "*.cs", SearchOption.AllDirectories).Select(Path.GetFileName).ToHashSet();
        var named = Regex.Matches(Map, @"`([A-Za-z.]+\.cs)`").Select(m => m.Groups[1].Value).Distinct();
        var gone = named.Where(name => !present.Contains(name)).ToList();
        Assert.True(gone.Count == 0, $"в карте есть, а файла нет: {string.Join(", ", gone)}");
    }

    [Fact]
    public void WholeFoldersStillExist()
    {
        foreach (string folder in WholeFolders) Assert.True(Directory.Exists(Path.Combine(Part, folder)), folder);
    }
}
