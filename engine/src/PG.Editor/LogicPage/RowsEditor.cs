using PG.Editor.InputActions;
using PG.UIElements;

namespace PG.Editor.LogicPage;

/// <summary>
/// Список строк, которые правят на месте: методы интерфейса, поля структуры, значения перечисления.
/// У строки — имя, тип из списка (если он нужен), стрелки «выше» и «ниже» и «✕»; под строками — «＋».
/// Сам ничего не хранит: после каждой правки говорит, какими стали все строки (<see cref="Edited"/>).
/// Имя записывается, когда из поля ушли (Enter или щелчок мимо); Escape возвращает прежнее.
/// </summary>
public sealed class RowsEditor : VisualElement
{
    private readonly VisualElement lines = new();
    private readonly List<TextField> names = [];
    private readonly List<DropdownField> kinds = [];
    private List<NamedRow> rows = [];
    private IReadOnlyList<string> types = [];
    private NamedRow fresh = new("", "");
    private string shape = "?";

    public RowsEditor()
    {
        AddToClassList("lg-members");
        AddButton = InputLook.Small("＋", Append);
        Add(lines);
        Add(AddButton);
        lines.AddToClassList("lg-members");
    }

    /// <summary>Строки поменяли: все строки, как они теперь стоят.</summary>
    public event Action<IReadOnlyList<NamedRow>>? Edited;

    public Button AddButton { get; }

    /// <summary>Поля имён по порядку строк.</summary>
    public IReadOnlyList<TextField> Names => names;

    /// <summary>Списки типов по порядку строк; пусто, если у строк только имя.</summary>
    public IReadOnlyList<DropdownField> Kinds => kinds;

    /// <summary>Строки, как они показаны.</summary>
    public IReadOnlyList<NamedRow> Rows => rows;

    /// <summary>Показать строки. rowTypes — из чего выбирают тип строки (пусто — только имя); added — что добавляет «＋».</summary>
    public void Show(IReadOnlyList<NamedRow> shown, IReadOnlyList<string> rowTypes, NamedRow added)
    {
        rows = [.. shown];
        fresh = added;
        string now = $"{rows.Count}|{string.Join(',', rowTypes)}";
        if (now != shape)
        {
            types = rowTypes;
            Build();
        }
        shape = now;
        for (int n = 0; n < rows.Count; n++)
        {
            if (names[n].value != rows[n].Name) names[n].SetValueWithoutNotify(rows[n].Name);
            if (types.Count > 0 && kinds[n].value != rows[n].Type) kinds[n].SetValueWithoutNotify(rows[n].Type);
        }
    }

    private void Build()
    {
        lines.Clear();
        names.Clear();
        kinds.Clear();
        for (int n = 0; n < rows.Count; n++) lines.Add(Line(n));
    }

    private Row Line(int number)
    {
        var line = new Row();
        line.AddToClassList("lg-member");
        var name = new TextField();
        name.RegisterCallback<FocusOutEvent>(e => Renamed(number, name, e.cancelled));
        names.Add(name);
        line.Add(name);
        if (types.Count > 0)
        {
            var kind = new DropdownField(null, [.. types], -1);
            kind.RegisterValueChangedCallback(e => Tell(Replaced(number, rows[number] with { Type = e.newValue })));
            kinds.Add(kind);
            line.Add(kind);
        }
        line.Add(InputLook.Small("↑", () => Swap(number, number - 1)));
        line.Add(InputLook.Small("↓", () => Swap(number, number + 1)));
        line.Add(InputLook.Small("✕", () => Tell([.. rows.Where((_, n) => n != number)])));
        return line;
    }

    private void Renamed(int number, TextField field, bool cancelled)
    {
        string typed = field.value.Trim();
        string was = rows[number].Name;
        if (cancelled || typed.Length == 0 || typed == was) field.SetValueWithoutNotify(was);
        else Tell(Replaced(number, rows[number] with { Name = typed }));
    }

    private List<NamedRow> Replaced(int number, NamedRow row)
    {
        List<NamedRow> changed = [.. rows];
        changed[number] = row;
        return changed;
    }

    private void Swap(int a, int b)
    {
        if (b < 0 || b >= rows.Count) return;
        List<NamedRow> changed = [.. rows];
        (changed[a], changed[b]) = (changed[b], changed[a]);
        Tell(changed);
    }

    private void Append() => Tell([.. rows, fresh]);

    private void Tell(List<NamedRow> changed) => Edited?.Invoke(changed);
}
