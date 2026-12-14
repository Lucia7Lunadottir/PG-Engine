using System.Numerics;
using PG.Editor.Timeline;
using PG.UIElements;

namespace PG.Editor.Texts;

/// <summary>
/// Таблица переводов: шапка (ключ и языки) и строки. Рисует только те строки, что видны, — в таблице их бывают тысячи.
/// <para>
/// Щелчок выбирает строку (Ctrl — добавить, Shift — диапазон), двойной щелчок по ячейке правит её на месте
/// (текст с переносами строк правят справа), правая кнопка — меню строки или языка в шапке, колесо — прокрутка
/// (с Shift — вбок). Пустой перевод подсвечен оранжевым, повторяющийся ключ — красным.
/// </para>
/// </summary>
public sealed class TextsTable : VisualElement
{
    public const float RowHeight = 28;
    public const float Column = 190;
    private const float Bar = 8;
    private const int DoubleClickMs = 400;

    private TextsState state = TextsState.Empty;
    private List<int> shown = [];
    private readonly HashSet<int> selected = [];
    private int current = -1;
    private int first;
    private float shift;
    private (int Row, int Column)? editing;
    private TextField? editor;          // поле поверх ячейки, пока её правят: таблицу под ним не перестраиваем
    private long lastDown;
    private (int Row, int Column) lastCell = (-1, -1);
    private bool onBar;

    public TextsTable()
    {
        AddToClassList("tx-table");
        RegisterCallback<GeometryChangedEvent>(_ => Redraw());
        RegisterCallback<PointerDownEvent>(e => Down(e.localPosition, e.ctrlKey, e.shiftKey));
        RegisterCallback<PointerMoveEvent>(e => { if (e.pressed && onBar) Drag(e.localPosition.Y); });
        RegisterCallback<PointerUpEvent>(_ => onBar = false);
        RegisterCallback<ContextClickEvent>(e => Context(e.localPosition, e.position));
        RegisterCallback<WheelEvent>(e => Wheel(e.delta, e.shiftKey));
        RegisterCallback<KeyDownEvent>(e => Key(e.key));
    }

    /// <summary>Выбрали строку таблицы (её номер в таблице; −1 — ничего).</summary>
    public event Action<int>? Picked;

    /// <summary>Ячейку поправили на месте: строка, столбец, новый текст.</summary>
    public event Action<int, int, string>? Edited;

    /// <summary>Правая кнопка по строкам: какие выбраны и где показать меню (на странице окна).</summary>
    public event Action<IReadOnlyList<int>, Vector2>? RowMenu;

    /// <summary>Правая кнопка по языку в шапке.</summary>
    public event Action<string, Vector2>? LanguageMenu;

    /// <summary>Номера строк, которые сейчас показаны (после фильтра и поиска).</summary>
    public IReadOnlyList<int> Shown => shown;

    /// <summary>Выбранные строки.</summary>
    public IReadOnlyCollection<int> Selected => selected;

    /// <summary>Ячейка, которую правят на месте.</summary>
    public (int Row, int Column)? Editing => editing;

    /// <summary>Показать таблицу и какие её строки подходят под фильтр и поиск.</summary>
    public void Show(TextsState now, List<int> rows)
    {
        state = now;
        shown = rows;
        selected.RemoveWhere(row => !rows.Contains(row));
        current = now.Row;
        if (current >= 0 && rows.Contains(current) && selected.Count == 0) selected.Add(current);
        first = Math.Clamp(first, 0, Math.Max(0, shown.Count - Fitting()));
        Redraw();
    }

    /// <summary>Прокрутить так, чтобы строка была видна.</summary>
    public void Reveal(int row)
    {
        int at = shown.IndexOf(row);
        if (at < 0) return;
        if (at < first) first = at;
        else if (at >= first + Fitting()) first = at - Fitting() + 1;
        Redraw();
    }

    private int Columns => state.Languages.Count + 1;

    /// <summary>Сколько строк помещается под шапкой.</summary>
    private int Fitting() => Math.Max(1, (int)((layout.height - RowHeight) / RowHeight));

    /// <summary>Ячейка под точкой: место строки в показанных (−1 — шапка, −2 — мимо) и столбец.</summary>
    private (int At, int Column) Cell(Vector2 at)
    {
        int column = (int)MathF.Floor((at.X + shift) / Column);
        if (column < 0 || column >= Columns) return (-2, -1);
        if (at.Y < RowHeight) return (-1, column);
        int place = first + (int)MathF.Floor((at.Y - RowHeight) / RowHeight);
        return place < shown.Count ? (place, column) : (-2, column);
    }

    // --- мышь и клавиши -------------------------------------------------------------------------------

    private void Down(Vector2 at, bool ctrl, bool shiftKey)
    {
        if (at.X >= layout.width - Bar - 2 && shown.Count > Fitting())
        {
            onBar = true;
            Drag(at.Y);
            return;
        }
        var (place, column) = Cell(at);
        if (place < 0) return;
        int row = shown[place];
        long now = Environment.TickCount64;
        bool twice = lastCell == (row, column) && now - lastDown <= DoubleClickMs;
        (lastDown, lastCell) = (twice ? 0 : now, (row, column));
        if (twice)
        {
            Edit(row, column);
            return;
        }
        Select(place, ctrl, shiftKey);
        Picked?.Invoke(current);
        Redraw();
    }

    private void Select(int place, bool ctrl, bool range)
    {
        int row = shown[place];
        int from = shown.IndexOf(current);
        if (range && from >= 0)
        {
            selected.Clear();
            for (int i = Math.Min(from, place); i <= Math.Max(from, place); i++) selected.Add(shown[i]);
            return;
        }
        if (!ctrl) selected.Clear();
        if (ctrl && selected.Contains(row)) selected.Remove(row);
        else selected.Add(row);
        current = row;
    }

    private void Context(Vector2 at, Vector2 onPage)
    {
        var (place, column) = Cell(at);
        if (place == -1 && column > 0) LanguageMenu?.Invoke(state.Languages[column - 1], onPage);
        if (place < 0) return;
        int row = shown[place];
        if (!selected.Contains(row))
        {
            selected.Clear();
            selected.Add(row);
            current = row;
            Picked?.Invoke(row);
        }
        Redraw();
        RowMenu?.Invoke([.. selected.Order()], onPage);
    }

    private void Wheel(float notches, bool sideways)
    {
        if (sideways) shift = Math.Clamp(shift - notches * 60, 0, Math.Max(0, Columns * Column - layout.width + Bar));
        else first = Math.Clamp(first - (int)MathF.Round(notches * 3), 0, Math.Max(0, shown.Count - Fitting()));
        Redraw();
    }

    /// <summary>Бегунок прокрутки справа тянут мышью.</summary>
    private void Drag(float y)
    {
        float track = Math.Max(1, layout.height - RowHeight);
        int hidden = Math.Max(0, shown.Count - Fitting());
        first = Math.Clamp((int)MathF.Round((y - RowHeight) / track * shown.Count - Fitting() / 2f), 0, hidden);
        Redraw();
    }

    private void Key(string key)
    {
        int at = shown.IndexOf(current);
        int next = key switch { "Up" => at - 1, "Down" => at + 1, _ => -1 };
        if (key is not ("Up" or "Down") || next < 0 || next >= shown.Count) return;
        Select(next, ctrl: false, range: false);
        Picked?.Invoke(current);
        Reveal(current);
    }

    // --- правка на месте ------------------------------------------------------------------------------

    /// <summary>Править ячейку на месте. Текст с переносами строк так не правят: Enter закончил бы ввод — его правят справа.</summary>
    public void Edit(int row, int column)
    {
        if (row < 0 || row >= state.Rows.Count || column >= state.Rows[row].Length || state.Rows[row][column].Contains('\n')) return;
        editing = (row, column);
        editor = null;
        Redraw();
    }

    private void StopEditing(TextField field, bool accept)
    {
        if (editing is not { } cell) return;
        editing = null;
        editor = null;
        string value = field.value;
        Redraw();
        if (accept && value != state.Rows[cell.Row][cell.Column]) Edited?.Invoke(cell.Row, cell.Column, value);
    }

    // --- рисование ------------------------------------------------------------------------------------

    /// <summary>Перерисовать: шапка, видимые строки, бегунок прокрутки.</summary>
    public void Redraw()
    {
        if (editing is not null && editor is not null) return;      // печатают в ячейке: перестройка стёрла бы набранное
        Clear();
        float wide = layout.width;
        if (wide < 2) return;
        for (int i = 0; i < Fitting() + 1 && first + i < shown.Count; i++) Row(shown[first + i], RowHeight * (i + 1), i, wide);
        Add(StripShapes.Box(new Rect(0, 0, wide, RowHeight), "tx-head"));
        for (int column = 0; column < Columns; column++)
        {
            string title = column == 0 ? Inspector.EditorWords.Of("texts.key") : state.Languages[column - 1];
            Add(StripShapes.Text(new Rect(column * Column - shift + 8, 7, Column - 12, 14), title, "tl-dim"));
        }
        if (shown.Count <= Fitting()) return;
        float track = layout.height - RowHeight;
        float part = Math.Max(16, track * Fitting() / shown.Count);
        float top = RowHeight + (track - part) * first / Math.Max(1, shown.Count - Fitting());
        Add(StripShapes.Box(new Rect(wide - Bar, top, Bar - 2, part), "tx-thumb"));
    }

    private void Row(int row, float top, int stripe, float wide)
    {
        var cells = state.Rows[row];
        string look = selected.Contains(row) ? "tx-row-on" : stripe % 2 == 1 ? "tx-row-odd" : "";
        if (look.Length > 0) Add(StripShapes.Box(new Rect(0, top, wide, RowHeight), look));
        for (int column = 0; column < Columns && column < cells.Length; column++)
        {
            var box = new Rect(column * Column - shift, top, Column, RowHeight);
            string value = cells[column];
            if (value.Length == 0) Add(StripShapes.Box(box, "tx-empty"));
            else if (column == 0 && state.Twice.Contains(value)) Add(StripShapes.Box(box, "tx-twice"));
            if (editing == (row, column))
            {
                Add(Editor(box, value));
                continue;
            }
            string name = selected.Contains(row) ? "tx-on-text" : "tl-name";
            Add(StripShapes.Text(new Rect(box.x + 8, top + 7, Column - 12, 14), value.Replace("\n", " ⏎ "), name));
        }
    }

    /// <summary>Поле ввода поверх ячейки: Enter или щелчок мимо — принять, Escape — оставить как было.</summary>
    private TextField Editor(Rect box, string value)
    {
        var field = new TextField { value = value };
        field.AddToClassList("tx-editor");
        StripShapes.Place(field, new Rect(box.x + 2, box.y + 1, box.width - 4, box.height - 2));
        field.RegisterCallback<FocusOutEvent>(e => StopEditing(field, !e.cancelled));
        field.Focus();
        editor = field;
        return field;
    }
}
