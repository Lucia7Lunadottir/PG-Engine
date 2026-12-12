namespace PG;

/// <summary>
/// Файлы игры, как File в C# (её 12.12: «ноды для работы с файлами, как WriteAllText»):
/// <c>Files.WriteAllText("notes/day1.txt", text)</c>, <c>Files.ReadAllText("notes/day1.txt")</c>.
/// Все пути — внутри папки игрока <see cref="Folder"/> (как Application.persistentDataPath): там же настройки и сохранения,
/// но свои файлы лежат отдельно, в Files/. Путь наружу («../», «/home/…») не выполняется — в «Консоль» пишется
/// предупреждение. Так игра не испортит чужие файлы, и так же устроено на консолях. Ошибки не роняют игру: чтение
/// пропавшего файла — пустой текст, запись не вышла — false.
/// </summary>
public static class Files
{
    /// <summary>Папка файлов игры; пусто — игра запущена без папки игрока, файлов нет.</summary>
    public static string Folder => Prefs.Folder is { } player ? Path.Combine(player, "Files") : "";

    public static bool WriteAllText(string path, string text) => Use(path, full =>
    {
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    });

    public static bool AppendAllText(string path, string text) => Use(path, full =>
    {
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.AppendAllText(full, text);
    });

    /// <summary>Текст файла; нет файла — пустой текст.</summary>
    public static string ReadAllText(string path)
    {
        string text = "";
        Use(path, full => text = File.Exists(full) ? File.ReadAllText(full) : "");
        return text;
    }

    public static bool Exists(string path)
    {
        bool found = false;
        Use(path, full => found = File.Exists(full));
        return found;
    }

    public static bool Delete(string path) => Use(path, full =>
    {
        if (File.Exists(full)) File.Delete(full);
    });

    /// <summary>Имена файлов в папке (без пути), по алфавиту; "" — сама папка Files.</summary>
    public static string[] List(string folder = "")
    {
        string[] names = [];
        Use(folder.Length == 0 ? "." : folder, full =>
            names = Directory.Exists(full) ? [.. Directory.GetFiles(full).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)] : []);
        return names;
    }

    /// <summary>Сделать с полным путём; путь наружу, без папки игрока или ошибка диска — false и предупреждение.</summary>
    private static bool Use(string path, Action<string> act)
    {
        var root = Folder;
        if (root.Length == 0) return false;
        var full = Path.GetFullPath(Path.Combine(root, path ?? ""));
        if (full != root && !full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        {
            Debug.LogWarning($"Files: «{path}» — вне папки игры, не трогаю");
            return false;
        }
        try
        {
            act(full);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Debug.LogWarning($"Files: «{path}» — {e.Message}");
            return false;
        }
    }
}
