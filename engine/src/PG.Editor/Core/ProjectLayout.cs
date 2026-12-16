using System.Text.RegularExpressions;

namespace PG.Editor.Core;

/// <summary>
/// Папки проекта (перенос с editor core/layout.py и free_name.py): Assets — всё, что делает человек, ProjectSettings —
/// настройки, Library — кэш. Внутри редактора «проект» — это папка Assets, поэтому пути в сценах от раскладки не зависят.
/// Старый проект без Assets тоже работает: у него всё в одной папке, а кэш в .pg.
/// </summary>
public static partial class ProjectLayout
{
    public const string Assets = "Assets", Settings = "ProjectSettings", Library = "Library", OldLibrary = ".pg";

    /// <summary>Отличает наш проект от проекта Unity: у него такие же папки.</summary>
    public static readonly string Mark = $"{Settings}/Project.pgproject";

    private static readonly string[] Stays = ["Game.csproj", "Game.slnx"];
    private static readonly string[] ToSettings = ["Input.pginput", "Layers.pglayers"];
    private const string Ignore = "/Library/\n/.pg/\n/Build/\n";

    /// <summary>Переносы файлов и папок — через эту функцию (в тесте — с отказом на n-м шаге, как при полном диске).</summary>
    public static Action<string, string> Move { get; set; } = (from, to) =>
    {
        if (Directory.Exists(from)) Directory.Move(from, to);
        else File.Move(from, to);
    };

    private static string Full(string path) => Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar);

    /// <summary>project — папка Assets нашего проекта.</summary>
    public static bool IsNew(string project) => Path.GetFileName(Full(project)) == Assets && File.Exists(Path.Combine(Path.GetDirectoryName(Full(project))!, Mark));

    /// <summary>Папку выбрал человек: где лежат файлы игры.</summary>
    public static string Content(string folder) => File.Exists(Path.Combine(folder, Mark)) ? Path.Combine(Full(folder), Assets) : Full(folder);

    public static string Root(string project) => IsNew(project) ? Path.GetDirectoryName(Full(project))! : Full(project);

    public static string SettingsOf(string project) => IsNew(project) ? Path.Combine(Root(project), Settings) : Full(project);

    public static string LibraryOf(string project) => Path.Combine(Root(project), IsNew(project) ? Library : OldLibrary);

    /// <summary>Папки нового проекта. Возвращает папку Assets.</summary>
    public static string Prepare(string folder)
    {
        foreach (var name in new[] { Assets, Settings, Library }) Directory.CreateDirectory(Path.Combine(folder, name));
        var mark = Path.Combine(folder, Mark);
        if (!File.Exists(mark))
            File.WriteAllText(mark, PyJson.Write(new System.Text.Json.Nodes.JsonObject { ["format"] = 1, ["name"] = Path.GetFileName(Full(folder)) }) + "\n");
        var ignore = Path.Combine(folder, ".gitignore");
        if (!File.Exists(ignore)) File.WriteAllText(ignore, Ignore);
        return Path.Combine(Full(folder), Assets);
    }

    public static bool CanMigrate(string folder) =>
        Directory.Exists(folder) && !IsNew(folder) && !File.Exists(Path.Combine(folder, Mark))
        && !new[] { Assets, Settings, Library }.Any(n => Path.Exists(Path.Combine(folder, n)));

    /// <summary>Перенести старый проект. Файлы не копируются и не удаляются, а переезжают; при сбое возвращаются на место.</summary>
    public static string Migrate(string folder)
    {
        if (!CanMigrate(folder)) throw new InvalidOperationException("project is already migrated");
        var entries = Directory.EnumerateFileSystemEntries(folder).Where(p => !Path.GetFileName(p).StartsWith('.') && !Stays.Contains(Path.GetFileName(p)))
            .Order(StringComparer.Ordinal).ToList();
        foreach (var name in new[] { Assets, Settings, Library }) Directory.CreateDirectory(Path.Combine(folder, name));
        var moved = new List<(string From, string To)>();
        try
        {
            foreach (var path in entries)
            {
                var target = Path.Combine(folder, ToSettings.Contains(Path.GetFileName(path)) ? Settings : Assets, Path.GetFileName(path));
                Move(path, target);
                moved.Add((path, target));
            }
            var changed = new[] { Path.Combine(folder, "Game.csproj"), Path.Combine(folder, Assets, "Editor", "Editor.csproj") }
                .Where(File.Exists).ToDictionary(p => p, File.ReadAllText);
            try
            {
                foreach (var (path, text) in changed) File.WriteAllText(path, Rewritten(text));
                Prepare(folder);
            }
            catch (IOException)
            {
                foreach (var (path, text) in changed) File.WriteAllText(path, text);
                throw;
            }
        }
        catch (IOException)
        {
            for (int i = moved.Count - 1; i >= 0; i--) Move(moved[i].To, moved[i].From);
            foreach (var name in new[] { Assets, Settings, Library })
            {
                var dir = Path.Combine(folder, name);
                if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
            }
            throw;
        }
        return Path.Combine(Full(folder), Assets);
    }

    [GeneratedRegex(@"([""> ;])\.pg/")]
    private static partial Regex OldCache();

    /// <summary>Пути внутри файла проекта C#.</summary>
    public static string Rewritten(string text)
    {
        text = text.Replace("\"../.pg/", $"\"../../{Library}/").Replace(">../.pg/", $">../../{Library}/");
        text = OldCache().Replace(text, m => m.Groups[1].Value + Library + "/");
        return text.Replace("=\"Scripts/", $"=\"{Assets}/Scripts/");
    }

    /// <summary>Имя для нового файла или папки, которого ещё нет: «Папка», «Папка 2», «Папка 3»…</summary>
    public static string FreePath(string folder, string name, string suffix = "")
    {
        var path = Path.Combine(folder, name + suffix);
        for (int number = 2; Path.Exists(path); number++) path = Path.Combine(folder, $"{name} {number}{suffix}");
        return path;
    }
}
