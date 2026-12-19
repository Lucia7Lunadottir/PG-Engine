using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Xunit;

namespace PG.Game.Tests;

/// <summary>
/// Карта движка (docs/map) не устаревает: каждый файл части записан в её карте, и в карте нет файлов, которых уже нет.
/// Однотипные папки, где файлов десятки, карта описывает целиком (Components и Logic/Nodes у PG.Game).
/// Новая часть в карте — новая строка в <see cref="Parts"/>.
/// </summary>
public sealed class MapTests
{
    /// <summary>Часть движка: её папка в engine/src, какие файлы считаются, какие папки описаны целиком.</summary>
    public sealed record Part(string Name, string[] Patterns, string[] WholeFolders, string Map = "")
    {
        /// <summary>Файл карты в docs/map: свой у части или общий (мелкие части — в Small.md).</summary>
        public string MapFile => Map.Length > 0 ? Map : Name;
    }

    private static readonly Part[] All =
    [
        new("PG.Game", ["*.cs"], ["Components", "Logic/Nodes", "Graphs/Shader", "Graphs/Vfx", "Graphs/Logic"]),
        new("PG.Rendering", ["*.cs", "*.sdsl.txt"], ["Fonts"]),
        new("PG.Core", ["*.cs"], []),
        new("PG.EditorHost", ["*.cs"], []),
        new("PG.Ui", ["*.cs"], []),
        new("PG.LogicGraph", ["*.cs"], []),
        new("PG.Generators", ["*.cs"], [], "Small"),
        new("PG.Physics", ["*.cs"], [], "Small"),
        new("PG.Navigation", ["*.cs"], [], "Small"),
        new("PG.Audio", ["*.cs"], [], "Small"),
        new("PG.Devices", ["*.cs"], [], "Small"),
        new("PG.Particles", ["*.cs"], [], "Small"),
        new("PG.Import", ["*.cs"], [], "Small"),
    ];

    public static TheoryData<string> Parts() => [.. All.Select(p => p.Name)];

    private static Part Of(string name) => All.Single(p => p.Name == name);

    private static string Root([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../.."));

    private static string Folder(Part part) => Path.Combine(Root(), "engine/src", part.Name);

    private static string Map(Part part) => File.ReadAllText(Path.Combine(Root(), "docs/map", part.MapFile + ".md"));

    /// <summary>Файлы, которые карта называет: всё в `…`, что кончается на .cs или .sdsl.txt (можно с папкой: `Fur/FurLook.cs`).</summary>
    private static HashSet<string> Named(Part part) =>
        [.. Regex.Matches(Map(part), @"`([A-Za-z0-9./]+\.(?:cs|sdsl\.txt))`").Select(m => Path.GetFileName(m.Groups[1].Value))];

    private static List<string> Files(Part part)
    {
        string folder = Folder(part);
        return [.. part.Patterns.SelectMany(pattern => Directory.EnumerateFiles(folder, pattern, SearchOption.AllDirectories))
            .Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/'))
            .Where(path => !path.StartsWith("obj/") && !path.StartsWith("bin/"))];
    }

    [Theory]
    [MemberData(nameof(Parts))]
    public void EveryFileIsOnTheMap(string name)
    {
        var part = Of(name);
        var files = Files(part).Where(path => !part.WholeFolders.Any(folder => path.StartsWith(folder + "/"))).ToList();
        Assert.True(files.Count > 0, $"исходники {name} не найдены");       // иначе тест молчал бы, ничего не проверив
        var named = Named(part);
        var missing = files.Where(path => !named.Contains(Path.GetFileName(path))).ToList();
        Assert.True(missing.Count == 0, $"нет в docs/map/{part.MapFile}.md: {string.Join(", ", missing)}");
    }

    [Theory]
    [MemberData(nameof(Parts))]
    public void MapNamesNoGoneFiles(string name)
    {
        var part = Of(name);
        // карта может сослаться и на файл другой части (`PG.EditorHost/Play/PlayUi.cs`): ищем по всему движку
        var present = Directory.EnumerateFiles(Path.Combine(Root(), "engine/src"), "*", SearchOption.AllDirectories)
            .Where(path => !path.Contains("/obj/") && !path.Contains("/bin/")).Select(Path.GetFileName).ToHashSet();
        var gone = Named(part).Where(file => !present.Contains(file)).ToList();
        Assert.True(gone.Count == 0, $"в docs/map/{part.MapFile}.md есть, а файла нет: {string.Join(", ", gone)}");
    }

    [Theory]
    [MemberData(nameof(Parts))]
    public void WholeFoldersStillExist(string name)
    {
        var part = Of(name);
        foreach (string folder in part.WholeFolders) Assert.True(Directory.Exists(Path.Combine(Folder(part), folder)), $"{name}/{folder}");
    }
}
