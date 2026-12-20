using PG.UIElements;

namespace PG.Editor.LogicPage;

/// <summary>
/// Список строк, из которых выбирают одну или несколько: переменные графа, интерфейсы и типы проекта.
/// Сам ничего не хранит: показывает и говорит, по какой строке щёлкнули (один раз или дважды).
/// </summary>
public sealed class ChoiceRows : VisualElement
{
    private const int DoubleClickMs = 400;

    private readonly Dictionary<string, Button> rows = [];
    private string shape = "";
    private string lastClicked = "";
    private long lastClick;

    public ChoiceRows() => AddToClassList("lg-rows");

    /// <summary>Щёлкнули строку: её ключ.</summary>
    public event Action<string>? Chosen;

    /// <summary>Щёлкнули строку дважды.</summary>
    public event Action<string>? Twice;

    /// <summary>Ключи строк по порядку.</summary>
    public IReadOnlyList<string> Keys => [.. rows.Keys];

    /// <summary>Кнопка строки по ключу.</summary>
    public Button RowOf(string key) => rows[key];

    /// <summary>Показать строки; on — ключи отмеченных. Строки строятся заново, только если поменялись они сами.</summary>
    public void Show(IReadOnlyList<(string Key, string Title)> items, IReadOnlyCollection<string> on)
    {
        string now = string.Join('\n', items.Select(i => $"{i.Key}\t{i.Title}"));
        if (now != shape) Build(items);
        shape = now;
        style.display = items.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;       // пустая рамка похожа на поле ввода
        foreach (var (key, row) in rows) row.EnableInClassList("lg-on", on.Contains(key));
    }

    private void Build(IReadOnlyList<(string Key, string Title)> items)
    {
        Clear();
        rows.Clear();
        foreach (var (key, title) in items)
        {
            var row = new Button(() => Clicked(key)) { text = title };
            row.AddToClassList("lg-row");
            rows[key] = row;
            Add(row);
        }
    }

    private void Clicked(string key)
    {
        long now = Environment.TickCount64;
        bool twice = key == lastClicked && now - lastClick <= DoubleClickMs;
        lastClicked = twice ? "" : key;
        lastClick = now;
        if (twice) Twice?.Invoke(key);
        else Chosen?.Invoke(key);
    }
}
