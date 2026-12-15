using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.ProjectFiles;

/// <summary>
/// Полоска над файлами «Проекта»: вверх, путь открытой папки (<see cref="ProjectPath"/>: кнопки папок или текст), поиск по всему проекту, сортировка, плитки или список,
/// размер плиток. Сама ничего не решает: говорит окну, что поменяли.
/// </summary>
public sealed class ProjectBar : VisualElement
{
    private static readonly string[] Sorts = ["name", "type", "date"];

    private readonly Button up;
    private readonly ProjectPath where = new();
    private readonly TextField search = new();
    private readonly DropdownField sort;
    private readonly Button tiles;
    private readonly SliderInt size = new(null, 32, 96);

    /// <summary>Подняться в папку выше.</summary>
    public event Action? UpWanted;

    /// <summary>Поменяли вид: что именно (search, sort, tiles, size) и на что.</summary>
    public event Action<string, object>? Changed;

    public Button Up => up;

    public TextField Search => search;

    public DropdownField Sort => sort;

    public Button TilesButton => tiles;

    public SliderInt Size => size;

    /// <summary>Строка пути открытой папки: кнопки папок или текст.</summary>
    public ProjectPath Path => where;

    public ProjectBar()
    {
        AddToClassList("pj-bar");
        style.flexDirection = FlexDirection.Row;
        style.alignItems = Align.Center;
        up = new Button(() => UpWanted?.Invoke()) { text = "↑", tooltip = EditorWords.Of("project.up") };
        up.AddToClassList("pj-small");
        search.placeholder = EditorWords.Of("hierarchy.search");
        search.AddToClassList("pj-search");
        search.RegisterValueChangedCallback(e => Changed?.Invoke("search", e.newValue));
        sort = new DropdownField(null, [.. Sorts], 0)
        {
            formatListItemCallback = name => EditorWords.Of($"project.sort_{name}"),
            tooltip = EditorWords.Of("project.sort"),
        };
        sort.AddToClassList("pj-sort");
        sort.RegisterValueChangedCallback(e => Changed?.Invoke("sort", e.newValue));
        tiles = new Button { text = "▦", tooltip = EditorWords.Of("project.tiles") };
        tiles.AddToClassList("pj-small");
        tiles.clicked += () => Changed?.Invoke("tiles", !tiles.ClassListContains("pj-on"));
        size.AddToClassList("pj-size");
        size.RegisterValueChangedCallback(e => Changed?.Invoke("size", e.newValue));
        Add(up);
        Add(where);
        Add(search);
        Add(sort);
        Add(tiles);
        Add(size);
    }

    public void Show(ProjectState state)
    {
        bool searching = state.Search.Length > 0;
        up.SetEnabled(state.CanUp);
        up.style.display = state.Tiles && !searching ? DisplayStyle.Flex : DisplayStyle.None;      // путь и «вверх» — про открытую папку: в списке и поиске их нет
        where.style.display = state.Tiles && !searching ? DisplayStyle.Flex : DisplayStyle.None;
        where.Show(state.Root, state.Folder);
        if (search.value != state.Search) search.SetValueWithoutNotify(state.Search);
        sort.SetValueWithoutNotify(state.Sort);
        tiles.EnableInClassList("pj-on", state.Tiles);
        size.SetValueWithoutNotify(state.Size);
    }
}
