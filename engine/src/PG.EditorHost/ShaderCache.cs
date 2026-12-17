using System.Runtime.InteropServices;
using Stride.Core.IO;

namespace PG.EditorHost;

/// <summary>
/// Где лежат готовые шейдеры: Library/Shaders/платформа. Имя файла — отпечаток содержимого, а не время: пересборка движка
/// и смена платформы кэш не сбрасывают. У движка есть и общий запас на все проекты.
/// </summary>
public static class ShaderCache
{
    private const string Mount = "/cache", Half = ".tmp";

    /// <summary>
    /// Каким API идёт движок: у каждого свои готовые шейдеры (SPIR-V у Vulkan, DXBC у Direct3D). Спрашивается у загруженного
    /// Stride.Graphics, а не задаётся при сборке: в игре с несколькими API (GraphicsChoice) код движка у всех API один и тот же.
    /// </summary>
    private static string Graphics => Stride.Graphics.GraphicsDevice.Platform.ToString().ToLowerInvariant();

    public static string Platform => $"{(OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsAndroid() ? "android" : "linux")}-{RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant()}-{Graphics}";

    /// <summary>Общий запас: новый проект не собирает шейдеры движка заново.</summary>
    private static string Shared => Path.Combine(UserData, "pg-engine", "Shaders", Platform);

    /// <summary>
    /// Папка данных пользователя (~/.local/share). Без HOME (бывает в тестах) она пустая, и кэш появлялся рядом, в текущей
    /// папке (editor/pg-engine/Shaders, 14.12) — тогда во временную папку системы.
    /// </summary>
    private static string UserData => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) is { Length: > 0 } home ? home : Path.GetTempPath();

    /// <summary>Откуда взять готовые; у собранной игры — из её же папки.</summary>
    public static string? Stock { get; set; }

    private static string? current;

    /// <summary>Куда сейчас складываются готовые шейдеры.</summary>
    public static string? Folder => current;

    /// <summary>project — папка файлов игры; null — проекта ещё нет.</summary>
    public static void Use(string? project)
    {
        // PG_SHADER_CACHE — своя папка для замеров: не дописывать шейдеры в Library чужого проекта (17.12)
        var folder = Environment.GetEnvironmentVariable("PG_SHADER_CACHE") is { Length: > 0 } own ? Path.Combine(own, Platform)
            : project is null ? Shared : Path.Combine(ProjectFolders.Library(project), "Shaders", Platform);
        if (folder == current) return;
        try
        {
            Directory.CreateDirectory(folder);
            if (!Fresh) Copy(Stock ?? Shared, folder, Linked && Stock is null);
            VirtualFileSystem.RemountFileSystem(Mount, folder);
            current = folder;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"shader cache: {e.Message}");      // не вышло — останется прежнее место
        }
    }

    /// <summary>Движок закрывается: новые шейдеры — в общий запас.</summary>
    public static void Share()
    {
        try
        {
            if (Stock is null && current is { } folder) Copy(folder, Shared);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"shader cache: {e.Message}");
        }
    }

    /// <summary>Начать с пустого места: так видно, какие шейдеры нужны именно этой игре.</summary>
    public static bool Fresh { get; set; }

    /// <summary>Сложить всё, что понадобилось, сюда.</summary>
    public static void Keep(string place)
    {
        if (current is { } folder) Copy(folder, place);
    }

    /// <summary>
    /// Для тестов (PG_SHADER_LINKS): проект ссылается на общий запас, а не копирует его. Иначе каждый тестовый проект занимал 280 МБ,
    /// и прогон всех тестов съедал весь диск. Файлы кэша не меняются: имя — отпечаток содержимого.
    /// </summary>
    private static bool Linked => Environment.GetEnvironmentVariable("PG_SHADER_LINKS") is { Length: > 0 };

    /// <summary>Только то, чего там ещё нет. Файл появляется под своим именем уже целым: сбой посреди записи кэш не испортит.</summary>
    private static void Copy(string from, string to, bool link = false)
    {
        if (from == to || !Directory.Exists(from)) return;
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            if (File.Exists(target) || file.EndsWith(Half, StringComparison.Ordinal)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var draft = $"{target}.{Environment.ProcessId}{Half}";
            if (link) File.CreateSymbolicLink(draft, file);
            else File.Copy(file, draft, true);
            File.Move(draft, target, true);
        }
    }
}

/// <summary>Папки проекта, как в editor/pg_editor/core/layout.py.</summary>
public static class ProjectFolders
{
    private const string Mark = "ProjectSettings/Project.pgproject";

    /// <summary>Кэш: рядом с Assets лежит Library, у старых проектов — .pg внутри.</summary>
    public static string Library(string folder) => UserFolder ?? (
        Path.GetFileName(folder) == "Assets" && Path.GetDirectoryName(folder) is { } root && File.Exists(Path.Combine(root, Mark)) ? Path.Combine(root, "Library") : Path.Combine(folder, ".pg"));

    /// <summary>У собранной игры всё, что она пишет, лежит у игрока, а не рядом с программой.</summary>
    public static string? UserFolder { get; set; }
}
