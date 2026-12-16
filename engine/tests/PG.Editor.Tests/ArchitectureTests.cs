using System.Runtime.CompilerServices;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>
/// Порядок в коде редактора на C#: окно не превращается в файл-свалку. Правила те же, что у Python-части
/// (editor/tests/test_architecture.py): файл — не длиннее 300 строк, и каждое окно стоит на <see cref="EditorWindow"/>.
/// Тест не ослаблять: файл вырос — делить его по смыслу.
/// </summary>
public sealed class ArchitectureTests
{
    private const int MostLines = 300;

    /// <summary>Долги: файлы, которые были длиннее до появления теста (16.12.2026). Новых сюда не добавлять; разделил — убери.</summary>
    private static readonly string[] Debts =
    [
        "EditorStyle.cs",                   // 550: стили всех окон одним текстом — делить по окнам
        "ExtensionHost.cs",                 // 404
        "ProjectFiles/FileGrid.cs",         // 369
        "Timeline/TimelineWindow.cs",       // 362
        "InputActions/InputWindow.cs",      // 344
        "Building/BuildWindow.cs",          // 334
        "Inspector/KeyStrips.cs",           // 326
        "InputActions/InputForms.cs",       // 308
        "EditorFields.cs",                  // 307
        "Hierarchy/HierarchyList.cs",       // 304
    ];

    private static string Source([CallerFilePath] string here = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../src/PG.Editor"));

    private static IEnumerable<string> Files() =>
        Directory.EnumerateFiles(Source(), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains("/obj/") && !path.Contains("/bin/"));

    private static string Short(string path) => Path.GetRelativePath(Source(), path).Replace('\\', '/');

    [Fact]
    public void NoFileIsADump()
    {
        var files = Files().ToList();
        Assert.True(files.Count > 100, "исходники редактора не найдены");       // иначе тест молчал бы, ничего не проверив
        var tooLong = files.Where(path => File.ReadLines(path).Count() > MostLines).Select(Short).Except(Debts).ToList();
        Assert.True(tooLong.Count == 0, $"длиннее {MostLines} строк: {string.Join(", ", tooLong)}");
    }

    [Fact]
    public void DebtsAreStillDebts()
    {
        // долг отдали (файл разделили) — строку из списка убрать, чтобы он не вырос снова незаметно
        var paid = Debts.Where(name => File.ReadLines(Path.Combine(Source(), name)).Count() <= MostLines).ToList();
        Assert.True(paid.Count == 0, $"уже не длинные, убери из Debts: {string.Join(", ", paid)}");
    }

    /// <summary>
    /// Весь движок, не только окна редактора (проверка 16.12: 18 файлов длиннее 300 строк никто не сторожил). Долги — файлы,
    /// которые уже были длинными в тот день; новых сюда не добавлять, разделил — убери.
    /// </summary>
    private static readonly string[] EngineDebts =
    [
        "PG.Ui/UIElements/Controls.cs", "PG.Game/Core/World.cs", "PG.Rendering/Animation/ModelBatches.cs", "PG.Ui/UiDocument.cs",
        "PG.Rendering/LiveLight.cs", "PG.Particles/Emitter.cs", "PG.EditorHost/Scene/SceneAnimators.cs", "PG.Rendering/Assets/AssetLibrary.cs",
        "PG.EditorHost/HostGame.cs", "PG.Game/Cameras/CameraRig.cs", "PG.Ui/UiPainter.cs", "PG.Navigation/Navigator.cs",
        "PG.Import/Unity/UnityParticles.cs", "PG.Rendering/Materials.cs", "PG.EditorHost/Play/PlayGame.cs", "PG.Rendering/Views/TerrainView.cs",
        "PG.Physics/PhysicsWorld.cs", "PG.EditorHost/Play/PlayUi.cs",
    ];

    private static string Engine([CallerFilePath] string here = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "../../src"));

    private static IEnumerable<string> EngineFiles() =>
        Directory.EnumerateFiles(Engine(), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains("/obj/") && !path.Contains("/bin/") && !path.Contains("/PG.Editor/"));

    [Fact]
    public void NoEngineFileIsADump()
    {
        var files = EngineFiles().ToList();
        Assert.True(files.Count > 500, "исходники движка не найдены");
        string Rel(string path) => Path.GetRelativePath(Engine(), path).Replace('\\', '/');
        var tooLong = files.Where(path => File.ReadLines(path).Count() > MostLines).Select(Rel).Except(EngineDebts).ToList();
        Assert.True(tooLong.Count == 0, $"длиннее {MostLines} строк: {string.Join(", ", tooLong)}");
        var paid = EngineDebts.Where(name => File.ReadLines(Path.Combine(Engine(), name)).Count() <= MostLines).ToList();
        Assert.True(paid.Count == 0, $"уже не длинные, убери из EngineDebts: {string.Join(", ", paid)}");
    }

    [Fact]
    public void EveryWindowStandsOnEditorWindow()
    {
        var windows = typeof(EditorWindow).Assembly.GetTypes().Where(type => type.Name.EndsWith("Window") && !type.IsAbstract && type.IsClass).ToList();
        Assert.True(windows.Count > 10, "окна не найдены");
        var loose = windows.Where(type => !type.IsSubclassOf(typeof(EditorWindow))).Select(type => type.Name).ToList();
        Assert.True(loose.Count == 0, $"окно не наследник EditorWindow: {string.Join(", ", loose)}");
    }
}
