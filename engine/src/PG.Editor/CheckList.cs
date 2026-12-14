using System.Numerics;
using PG.UIElements;

namespace PG.Editor;

/// <summary>Строка списка с галочками: ключ, подпись, стоит ли галочка, можно ли её менять, подсказка.</summary>
public sealed record CheckItem(string Key, string Title, bool On, bool Enabled = true, string Tip = "");

/// <summary>
/// Список с галочками: какие строки взять и в каком порядке. Щелчок по строке выбирает её, по галочке — ставит и снимает;
/// строку можно перетащить мышью на другое место (если <see cref="Reorders"/>). Серая строка (Enabled = false) не меняется.
/// Сам ничего не хранит — говорит событиями, а новый список ему показывают (<see cref="Show"/>).
/// </summary>
public sealed class CheckList : VisualElement
{
    public const float RowHeight = 26;
    private const float DragFrom = 6;

    private IReadOnlyList<CheckItem> items = [];
    private readonly List<Row> rows = [];
    private int chosen;
    private (int From, float Y)? grab;
    private int over = -1;

    public CheckList()
    {
        AddToClassList("pg-checks");
        RegisterCallback<PointerDownEvent>(e => Down(e.localPosition));
        RegisterCallback<PointerMoveEvent>(e => { if (e.pressed) Move(e.localPosition); });
        RegisterCallback<PointerUpEvent>(_ => Up());
    }

    /// <summary>Строки можно перетаскивать на другое место.</summary>
    public bool Reorders { get; set; } = true;

    /// <summary>Поставили или сняли галочку: ключ строки и что стало.</summary>
    public event Action<string, bool>? Toggled;

    /// <summary>Строку перенесли: откуда и на какое место (номера строк).</summary>
    public event Action<int, int>? Moved;

    /// <summary>Выбрали другую строку.</summary>
    public event Action<int>? Chosen;

    /// <summary>Выбранная строка.</summary>
    public int Current => chosen;

    public IReadOnlyList<CheckItem> Items => items;

    /// <summary>Показать строки; выбранной остаётся строка с тем же номером.</summary>
    public void Show(IReadOnlyList<CheckItem> shown, int? choose = null)
    {
        items = shown;
        chosen = Math.Clamp(choose ?? chosen, 0, Math.Max(0, shown.Count - 1));
        Redraw();
    }

    /// <summary>Перенести выбранную строку на шаг вверх (−1) или вниз (1).</summary>
    public void MoveChosen(int step)
    {
        int to = chosen + step;
        if (chosen < 0 || to < 0 || to >= items.Count) return;
        int from = chosen;
        chosen = to;
        Moved?.Invoke(from, to);
    }

    private int RowAt(float y) => Math.Clamp((int)MathF.Floor(y / RowHeight), 0, Math.Max(0, items.Count - 1));

    private void Down(Vector2 at)
    {
        if (items.Count == 0) return;
        int row = RowAt(at.Y);
        if (row != chosen)
        {
            chosen = row;
            Chosen?.Invoke(row);
        }
        grab = Reorders ? (row, at.Y) : null;
        Mark();
    }

    private void Move(Vector2 at)
    {
        if (grab is not { } held || MathF.Abs(at.Y - held.Y) < DragFrom) return;
        int now = RowAt(at.Y);
        if (now == over) return;
        over = now;
        Mark();
    }

    private void Up()
    {
        if (grab is { } held && over >= 0 && over != held.From)
        {
            chosen = over;
            Moved?.Invoke(held.From, over);
        }
        (grab, over) = (null, -1);
        Mark();
    }

    /// <summary>
    /// Подсветить выбранную строку и место, куда несут. Строки при этом не строятся заново: под мышью может быть галочка,
    /// и если её пересоздать между нажатием и отпусканием, щелчок по ней пропадёт.
    /// </summary>
    private void Mark()
    {
        for (int n = 0; n < rows.Count; n++)
        {
            rows[n].EnableInClassList("pg-check-on", n == chosen);
            rows[n].EnableInClassList("pg-check-drop", n == over);
        }
    }

    private void Redraw()
    {
        Clear();
        rows.Clear();
        for (int n = 0; n < items.Count; n++)
        {
            var item = items[n];
            var row = new Row { tooltip = item.Tip };
            rows.Add(row);
            row.AddToClassList("pg-check-row");
            row.EnableInClassList("pg-check-off", !item.Enabled);
            var box = new Toggle { value = item.On };
            box.SetEnabled(item.Enabled);
            box.RegisterValueChangedCallback(e => Toggled?.Invoke(item.Key, e.newValue));
            var title = new Label(item.Title);
            title.AddToClassList("pg-check-title");
            row.Add(box);
            row.Add(title);
            Add(row);
        }
        Mark();
    }
}
