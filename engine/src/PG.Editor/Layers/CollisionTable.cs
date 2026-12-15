using PG.UIElements;

namespace PG.Editor.Layers;

/// <summary>
/// Таблица «Кто с кем сталкивается»: треугольник галочек, как матрица слоёв физики. Строки — слои по порядку, столбцы — те же
/// слои с конца; у каждой пары одна клетка. С линиями и заголовками (её снимок 10.12: «не хватает границ у таблицы»).
/// <para>
/// Пока слои те же, меняются только галочки (<see cref="Show"/>): таблица не перестраивается под мышью.
/// </para>
/// </summary>
public sealed class CollisionTable : VisualElement
{
    private readonly Dictionary<(string A, string B), Toggle> boxes = [];
    private List<string> shown = [];

    /// <summary>Галочку поменяли: пара слоёв и «сталкиваются ли».</summary>
    public event Action<string, string, bool>? Toggled;

    /// <summary>Галочки по парам слоёв (строка, столбец).</summary>
    public IReadOnlyDictionary<(string A, string B), Toggle> Boxes => boxes;

    public CollisionTable() => AddToClassList("ly-table");

    public void Show(LayersState state)
    {
        var names = state.AllLayers.ToList();
        if (!names.SequenceEqual(shown))
        {
            shown = names;
            Rebuild();
        }
        foreach (var ((a, b), box) in boxes)
            box.SetValueWithoutNotify(state.Collides(a, b));
    }

    private void Rebuild()
    {
        Clear();
        boxes.Clear();
        if (shown.Count == 0) return;
        var head = new Row();
        head.AddToClassList("ly-table-row");
        head.Add(Cell("", "ly-corner"));
        foreach (string name in Enumerable.Reverse(shown))
            head.Add(Cell(name, "ly-head"));
        Add(head);
        for (int y = 0; y < shown.Count; y++)
        {
            string a = shown[y];
            var row = new Row();
            row.AddToClassList("ly-table-row");
            row.Add(Cell(a, "ly-side"));
            foreach (string b in Enumerable.Reverse(shown.Skip(y)))        // правее диагонали клеток нет: пара уже есть выше
                row.Add(Box(a, b));
            Add(row);
        }
    }

    private static VisualElement Cell(string text, string kind)
    {
        var cell = new Label(text);
        cell.AddToClassList("ly-cell");
        cell.AddToClassList(kind);
        return cell;
    }

    private VisualElement Box(string a, string b)
    {
        var cell = new VisualElement();
        cell.AddToClassList("ly-cell");
        var box = new Toggle { tooltip = $"{a} + {b}" };
        box.RegisterValueChangedCallback(e => Toggled?.Invoke(a, b, e.newValue));
        cell.Add(box);
        boxes[(a, b)] = box;
        return cell;
    }
}
