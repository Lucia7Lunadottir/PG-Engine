using System.Text.Json;

namespace PG.Editor.ProjectFiles;

/// <summary>Папка в дереве слева. Path — от папки проекта («Models/Trees»); сама папка проекта — пустая строка.</summary>
public sealed record FolderRow(string Path, string Name, int Depth, bool Open, bool HasFolders, string Icon);

/// <summary>
/// Файл или папка справа. Name — как видно (у своих файлов без расширения), Full — имя файла целиком,
/// Icon — картинка (значок или миниатюра), Where — в какой папке лежит (видно при поиске по всему проекту).
/// </summary>
public sealed record FileRow(string Path, string Name, string Full, bool IsFolder, string Icon, string Where);

/// <summary>Что показывает окно «Проект» — ответ редактора на команду project_state.</summary>
/// <param name="Root">Имя папки проекта; пусто — проект не открыт.</param>
/// <param name="Folder">Открытая папка (путь от папки проекта).</param>
/// <param name="Where">Путь открытой папки словами: «Assets / Models».</param>
/// <param name="CanUp">Можно ли подняться выше (выше папки проекта — нельзя).</param>
/// <param name="Tree">Видимые строки дерева папок.</param>
/// <param name="Files">Файлы открытой папки или то, что нашёл поиск.</param>
/// <param name="Search">Что ищут; пусто — поиска нет.</param>
/// <param name="Sort">Сортировка: name, type или date.</param>
/// <param name="Tiles">Плитками (true) или списком.</param>
/// <param name="Size">Сторона картинки плитки.</param>
/// <param name="Selected">Выделенные файлы и папки.</param>
/// <param name="Rename">Какой файл редактор просит переименовать сейчас (только что созданный); пусто — никакой.</param>
/// <param name="Fresh">Этот файл только что создан: поле имени открывается пустым — печатать можно сразу.</param>
/// <param name="Asked">Растёт, когда файл просят показать или назвать: окно прокручивает к нему.</param>
public sealed record ProjectState(string Root, string Folder, string Where, bool CanUp, IReadOnlyList<FolderRow> Tree, IReadOnlyList<FileRow> Files,
    string Search, string Sort, bool Tiles, int Size, IReadOnlyList<string> Selected, string Rename, bool Fresh, int Asked)
{
    public static readonly ProjectState Empty = new("", "", "", false, [], [], "", "name", true, 56, [], "", false, 0);

    public static ProjectState Read(JsonElement s) => new(
        Text(s, "root"), Text(s, "folder"), Text(s, "where"), s.GetProperty("up").GetBoolean(),
        [.. s.GetProperty("tree").EnumerateArray().Select(FolderOf)], [.. s.GetProperty("files").EnumerateArray().Select(FileOf)],
        Text(s, "search"), Text(s, "sort"), s.GetProperty("tiles").GetBoolean(), s.GetProperty("size").GetInt32(),
        [.. s.GetProperty("selected").EnumerateArray().Select(p => p.GetString() ?? "")], Text(s, "rename"),
        s.TryGetProperty("fresh", out var fresh) && fresh.ValueKind == JsonValueKind.True, s.GetProperty("asked").GetInt32());

    private static string Text(JsonElement of, string name) => of.GetProperty(name).GetString() ?? "";

    private static FolderRow FolderOf(JsonElement f) =>
        new(Text(f, "path"), Text(f, "name"), f.GetProperty("depth").GetInt32(), f.GetProperty("open").GetBoolean(), f.GetProperty("kids").GetBoolean(), Text(f, "icon"));

    private static FileRow FileOf(JsonElement f) =>
        new(Text(f, "path"), Text(f, "name"), Text(f, "full"), f.GetProperty("dir").GetBoolean(), Text(f, "icon"), Text(f, "where"));
}

/// <summary>Пункт меню правой кнопки, как его даёт редактор: Do и Arg — что сказать редактору; Items — вложенное меню; пустой Title — черта.</summary>
public sealed record MenuItem(string Title, string Do, string Arg, bool Enabled, IReadOnlyList<MenuItem> Items)
{
    public static List<MenuItem> Read(JsonElement list) => [.. list.EnumerateArray().Select(One)];

    private static MenuItem One(JsonElement i) => new(
        i.GetProperty("title").GetString() ?? "", i.GetProperty("do").GetString() ?? "", i.GetProperty("arg").GetString() ?? "",
        i.GetProperty("on").GetBoolean(), Read(i.GetProperty("items")));
}
