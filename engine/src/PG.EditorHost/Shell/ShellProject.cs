using System.Security.Cryptography;
using System.Text;
using PG.Editor;

namespace PG.EditorHost.Shell;

/// <summary>
/// Окно «Проект» в хозяине окон — перенос с editor app/project_link.py, project_shown.py и remote_project.py: дерево папок,
/// файлы открытой папки или найденное, выделение, вид (поиск, сортировка, плитки). Пути — от папки проекта, сама папка — "".
/// Миниатюры: готовые из ~/.cache/pg-engine/thumbs (то же имя, что у Python); свои ещё не рисуются — у файла значок.
/// Ждут переноса: меню «Создать», переименование, перенос и вставка файлов (project_ops, project_menu, project_names).
/// </summary>
public sealed class ShellProject(Func<string?> root, Action changed, Action<string> picked)
{
    private static readonly string[] Service = [".meta", ".pgmodel"];
    private static readonly string[] Own = [".cs", ".pgmat", ".pgshader", ".pgsl", ".pgvfx", ".pgscene", ".pgprefab", ".pganim", ".anim", ".pgcontroller", ".pgpanel", ".pgtimeline"];
    private static readonly string[] Sorts = ["name", "type", "date"];
    private static readonly Dictionary<string, string> BySuffix = new()
    {
        ["pgscene"] = "scene", ["pgprefab"] = "prefab", ["cs"] = "script", ["pgmat"] = "material", ["pgshader"] = "sparkle", ["pgsl"] = "sparkle", ["pgvfx"] = "sparkle",
        ["pgtimeline"] = "record", ["pgdata"] = "data", ["anim"] = "animation", ["controller"] = "hero", ["pgcontroller"] = "hero", ["pganim"] = "animation",
        ["png"] = "image", ["jpg"] = "image", ["jpeg"] = "image", ["webp"] = "image", ["svg"] = "image",
        ["wav"] = "audio", ["ogg"] = "audio", ["mp3"] = "audio", ["flac"] = "audio",
        ["glb"] = "mesh", ["gltf"] = "mesh", ["fbx"] = "mesh", ["blend"] = "mesh", ["obj"] = "mesh",
    };
    private static readonly Dictionary<string, string> Colors = new()
    {
        ["folder"] = "#d9a94a", ["script"] = "#6cbf6c", ["scene"] = "#5c9ded", ["prefab"] = "#5c9ded", ["animation"] = "#45b8ac", ["hero"] = "#b07ee0", ["material"] = "#e8925a", ["data"] = "#d9c84a",
    };
    private static readonly string Thumbs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache", "pg-engine", "thumbs");

    private string? folder;
    private readonly HashSet<string> opened = [];
    private List<string> selection = [];
    private string search = "", sort = "name";
    private bool tiles = true;
    private int size = 64;

    private string? Root => root() is { } r ? Path.GetFullPath(r) : null;

    public void Teach(ShellAnswers answers)
    {
        answers.On("project_state", _ => State());
        answers.On("project_enter", w =>
        {
            var full = Full(ShellAnswers.Text(w, "path"));
            if (!Directory.Exists(full)) throw new EditorException($"no folder {ShellAnswers.Text(w, "path")}");
            Enter(full);
            return null;
        });
        answers.On("project_toggle", w =>
        {
            var full = Full(ShellAnswers.Text(w, "path"));
            if (!opened.Remove(full)) opened.Add(full);
            changed();
            return null;
        });
        answers.On("project_look", w =>
        {
            if (w.ContainsKey("search") && w["search"] is not null) search = ShellAnswers.Text(w, "search");
            if (ShellAnswers.Text(w, "sort") is { Length: > 0 } s)
                sort = Sorts.Contains(s) ? s : throw new EditorException($"no sort {s}: {string.Join(", ", Sorts)}");
            if (w.ContainsKey("tiles") && w["tiles"] is not null) tiles = ShellAnswers.Flag(w, "tiles");
            if (double.TryParse(ShellAnswers.Text(w, "size"), System.Globalization.CultureInfo.InvariantCulture, out var n)) size = Math.Clamp((int)n, 32, 96);
            changed();
            return null;
        });
        answers.On("project_select", w =>
        {
            selection = [.. Paths(w, "paths").Select(Full)];
            if (ShellAnswers.Text(w, "clicked") is { Length: > 0 } clicked && File.Exists(Full(clicked))) picked(Full(clicked));
            changed();
            return null;
        });
        answers.On("project_open", w =>
        {
            var full = Full(ShellAnswers.Text(w, "path"));
            if (Directory.Exists(full)) Enter(full);
            else picked(full);
            return null;
        });
        answers.On("project_named", _ => null);
        answers.On("project_carry", _ => null);
        answers.On("project_menu", _ => Array.Empty<object>());
    }

    private static IEnumerable<string> Paths(Dictionary<string, object?> w, string name) => w.GetValueOrDefault(name) switch
    {
        System.Text.Json.JsonElement { ValueKind: System.Text.Json.JsonValueKind.Array } json => json.EnumerateArray().Select(e => e.GetString() ?? ""),
        IEnumerable<string> list => list,
        _ => [],
    };

    /// <summary>Полный путь по пути от папки проекта; чужой путь — отказ.</summary>
    private string Full(string path)
    {
        var r = Root ?? throw new EditorException("no project is open");
        var full = Path.GetFullPath(path.Length > 0 ? Path.Combine(r, path) : r);
        return full == r || full.StartsWith(r + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? full : throw new EditorException($"{path} is outside the project");
    }

    private void Enter(string full)
    {
        folder = full;
        for (var p = Path.GetDirectoryName(full); p is not null && p.StartsWith(Root!, StringComparison.Ordinal); p = Path.GetDirectoryName(p)) opened.Add(p);
        selection = [.. selection.Where(s => Path.GetDirectoryName(s) == full)];
        changed();
    }

    private string Relative(string path) => path == Root ? "" : Path.GetRelativePath(Root!, path).Replace('\\', '/');

    private static bool Visible(string path) => !Path.GetFileName(path).StartsWith('.') && !Service.Any(s => path.EndsWith(s, StringComparison.Ordinal));

    private static List<string> Entries(string dir)
    {
        try { return [.. Directory.EnumerateFileSystemEntries(dir).Where(Visible)]; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    private List<string> Ordered(IEnumerable<string> paths, string how) => [.. paths.OrderBy(p => !Directory.Exists(p)).ThenBy(p => how switch
    {
        "type" => Path.GetExtension(p).ToLowerInvariant() + "|" + Path.GetFileName(p).ToLowerInvariant(),
        "date" => (long.MaxValue - File.GetLastWriteTimeUtc(p).Ticks).ToString("D20"),
        _ => Path.GetFileName(p).ToLowerInvariant(),
    }, StringComparer.Ordinal)];

    private static string Title(string path) =>
        File.Exists(path) && Own.Contains(Path.GetExtension(path).ToLowerInvariant()) ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);

    private static string Icon(string path)
    {
        string name = Directory.Exists(path) ? (Entries(path).Count > 0 ? "folder_full" : "folder") : BySuffix.GetValueOrDefault(Path.GetExtension(path).TrimStart('.').ToLowerInvariant(), "file");
        return ShellIcons.File(name, Colors.GetValueOrDefault(name, name == "folder_full" ? Colors["folder"] : "text"));
    }

    /// <summary>Готовая миниатюра, если Python или хозяин её уже нарисовали: имя — от пути и времени правки, как у Thumbs.place.</summary>
    private static string? Thumb(string path)
    {
        if (!File.Exists(path)) return null;
        long stamp = (File.GetLastWriteTimeUtc(path) - DateTime.UnixEpoch).Ticks * 100;
        var name = Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes($"{path}|{stamp}")))[..24] + ".png";
        var found = Path.Combine(Thumbs, name);
        return File.Exists(found) ? found : null;
    }

    private object State()
    {
        if (Root is not { } r)
            return new { root = "", folder = "", where = "", up = false, tree = Array.Empty<object>(), files = Array.Empty<object>(), search, sort, tiles, size, selected = Array.Empty<string>(), rename = "", fresh = false, asked = 0 };
        folder ??= r;
        var listed = search.Trim().Length > 0
            ? Directory.EnumerateFileSystemEntries(r, "*", SearchOption.AllDirectories).Where(p => Visible(p) && Path.GetFileName(p).Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)
                && !Path.GetRelativePath(r, p).Split(Path.DirectorySeparatorChar).Any(part => part.StartsWith('.')))
            : Entries(folder);
        var tree = new List<object>();
        void Add(string dir, int depth)
        {
            var kids = Ordered(Entries(dir), "name").Where(Directory.Exists).ToList();
            bool open = depth == 0 || opened.Contains(dir);
            tree.Add(new { path = Relative(dir), name = Path.GetFileName(dir), depth, open, kids = kids.Count > 0, icon = Icon(dir) });
            if (open) foreach (var kid in kids) Add(kid, depth + 1);
        }
        Add(r, 0);
        return new
        {
            root = Path.GetFileName(r), folder = Relative(folder), where = string.Join(" / ", [Path.GetFileName(r), .. Relative(folder).Split('/', StringSplitOptions.RemoveEmptyEntries)]),
            up = folder != r, tree,
            files = Ordered(listed, sort).Select(p => new { path = Relative(p), name = Title(p), full = Path.GetFileName(p), dir = Directory.Exists(p), icon = Thumb(p) ?? Icon(p), where = Relative(Path.GetDirectoryName(p)!) }),
            search, sort, tiles, size, selected = selection.Where(p => File.Exists(p) || Directory.Exists(p)).Select(Relative), rename = "", fresh = false, asked = 0,
        };
    }
}
