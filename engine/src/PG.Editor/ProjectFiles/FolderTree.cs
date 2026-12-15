using System.Numerics;
using PG.UIElements;

namespace PG.Editor.ProjectFiles;

/// <summary>
/// Место, на которое можно бросить файлы снаружи или объекты сцены: папка в дереве, плитка папки, само поле файлов.
/// Что с брошенным делать, решает окно (<see cref="ProjectWindow"/>): файлы — принести в проект, объекты — сделать префаб.
/// </summary>
public class DropPlace(string folder, Func<string, IReadOnlyList<string>, IReadOnlyList<string>, bool> dropped) : VisualElement, IDropTarget
{
    /// <summary>Папка, в которую упадёт брошенное (путь от папки проекта).</summary>
    public string Folder => folder;

    public bool Drop(IReadOnlyList<string> entities, IReadOnlyList<string> files) => dropped(folder, entities, files);
}

/// <summary>
/// Папки проекта слева: сама папка проекта первой строкой, под раскрытыми — их папки. Стрелка раскрывает и сворачивает,
/// щелчок по строке открывает папку справа. Открытая папка подсвечена; папка, на которую сейчас бросят файлы, — в рамке.
/// </summary>
public sealed class FolderTree : ScrollView
{
    private const float Indent = 14;

    private readonly Func<string, IReadOnlyList<string>, IReadOnlyList<string>, bool> dropped;
    private readonly List<(FolderRow Row, VisualElement Element)> rows = [];
    private IReadOnlyList<FolderRow> shown = [];

    /// <summary>Щёлкнули по папке: открыть её.</summary>
    public event Action<string>? Entered;

    /// <summary>Щёлкнули по стрелке: раскрыть или свернуть.</summary>
    public event Action<string>? Toggled;

    /// <summary>Правая кнопка на папке.</summary>
    public event Action<string, Vector2>? MenuWanted;

    /// <summary>Строки, как они видны: путь и имя.</summary>
    public IReadOnlyList<FolderRow> Rows => shown;

    public FolderTree(Func<string, IReadOnlyList<string>, IReadOnlyList<string>, bool> dropped)
    {
        this.dropped = dropped;
        AddToClassList("pj-tree");
    }

    public void Show(IReadOnlyList<FolderRow> folders, string current)
    {
        if (!folders.SequenceEqual(shown))
        {
            shown = folders;
            Rebuild();
        }
        foreach (var (row, element) in rows)
            element.EnableInClassList("pj-on", row.Path == current);
    }

    private void Rebuild()
    {
        Clear();
        rows.Clear();
        foreach (var folder in shown)
        {
            var row = new DropPlace(folder.Path, dropped);
            row.AddToClassList("pj-tree-row");
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.paddingLeft = 4 + folder.Depth * Indent;
            var arrow = new Label(folder.HasFolders && folder.Depth > 0 ? folder.Open ? "▾" : "▸" : "");
            arrow.AddToClassList("pj-arrow");
            arrow.RegisterCallback<ClickEvent>(_ => Toggled?.Invoke(folder.Path));
            var icon = new Image { source = folder.Icon };
            icon.AddToClassList("pj-tree-icon");
            var name = new Label(folder.Name);
            name.AddToClassList("pj-tree-name");
            name.RegisterCallback<ClickEvent>(_ => Entered?.Invoke(folder.Path));
            icon.RegisterCallback<ClickEvent>(_ => Entered?.Invoke(folder.Path));
            row.RegisterCallback<ContextClickEvent>(e => MenuWanted?.Invoke(folder.Path, e.position));
            row.Add(arrow);
            row.Add(icon);
            row.Add(name);
            Add(row);
            rows.Add((folder, row));
        }
    }

    /// <summary>Папка под точкой страницы; null — мимо строк.</summary>
    public string? FolderAt(Vector2 page)
    {
        if (!layout.Contains(page)) return null;
        var inside = page with { Y = page.Y + Node.Scroll };      // строки лежат в списке без учёта прокрутки
        foreach (var (row, element) in rows)
            if (element.layout.Contains(inside)) return row.Path;
        return null;
    }

    /// <summary>Обвести папку, на которую сейчас бросят перетаскиваемое; null — убрать рамку.</summary>
    public void Mark(string? folder)
    {
        foreach (var (row, element) in rows)
            element.EnableInClassList("pj-drop", folder is not null && row.Path == folder);
    }
}
