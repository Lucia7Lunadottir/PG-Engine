using System.Numerics;
using PG.UIElements;

namespace PG.Editor.InputActions;

/// <summary>
/// Раздел Interactions или Processors в свойствах «Управления»: заголовок со «＋» справа, под ним пункты по порядку —
/// у каждого стрелки порядка, «✕» и свои параметры. Сам ничего не хранит: показывает и говорит, что сделали.
/// <para>
/// Пока набор пунктов и их полей тот же, новые значения вписываются в те же поля (<see cref="Show"/>): форма не
/// перестраивается под мышью и не сбивает то, что печатают в соседнем поле.
/// </para>
/// </summary>
public sealed class InputStackView : VisualElement
{
    private readonly Label title = new();
    private readonly VisualElement items = new();
    private readonly Label empty = new();
    private readonly List<List<ParamEditor>> editors = [];
    private InputStack shown = new("", "", [], []);
    private string shape = "";

    /// <summary>Нажали «＋»: at — где показать меню с тем, что можно добавить.</summary>
    public event Action<Vector2>? AddWanted;

    /// <summary>Убрать пункт номер.</summary>
    public event Action<int>? Removed;

    /// <summary>Сдвинуть пункт: номер, шаг (−1 вверх, +1 вниз).</summary>
    public event Action<int, int>? Moved;

    /// <summary>Поменяли параметр: номер пункта, ключ, значение.</summary>
    public event Action<int, string, object>? Changed;

    /// <summary>Что можно добавить «＋».</summary>
    public IReadOnlyList<Choice> Choices => shown.Choices;

    /// <summary>Редакторы параметров пункта номер index (для тестов и проверки).</summary>
    public IReadOnlyList<ParamEditor> Editors(int index) => editors[index];

    public InputStackView()
    {
        AddToClassList("in-section");
        var head = new Row();
        title.AddToClassList("in-section-title");
        head.Add(title);
        var plus = InputLook.Small("＋", () => { });
        plus.RegisterCallback<ClickEvent>(_ => AddWanted?.Invoke(new Vector2(plus.layout.x, plus.layout.yMax)));
        head.Add(plus);
        Add(head);
        items.AddToClassList("in-stack");
        Add(items);
        empty.AddToClassList("in-hint");
        Add(empty);
    }

    public void Show(InputStack stack)
    {
        shown = stack;
        title.text = stack.Title;
        empty.text = stack.Empty;
        empty.style.display = stack.Items.Count == 0 ? DisplayStyle.Flex : DisplayStyle.None;
        string now = string.Join("|", stack.Items.Select(i => $"{i.Title}:{string.Join(",", i.Fields.Select(f => f.Key + f.Kind))}"));
        if (now == shape)
        {
            Refill(stack);
            return;
        }
        shape = now;
        Rebuild(stack);
    }

    /// <summary>Те же пункты и поля: только новые значения.</summary>
    private void Refill(InputStack stack)
    {
        for (int i = 0; i < stack.Items.Count; i++)
            for (int f = 0; f < stack.Items[i].Fields.Count; f++)
                editors[i][f].Show(stack.Items[i].Fields[f]);
    }

    private void Rebuild(InputStack stack)
    {
        items.Clear();
        editors.Clear();
        for (int i = 0; i < stack.Items.Count; i++)
            items.Add(Card(i, stack.Items[i], stack.Items.Count));
    }

    /// <summary>Карточка пункта: название, стрелки порядка, «✕», под ними параметры.</summary>
    private VisualElement Card(int index, StackItem item, int count)
    {
        var card = new VisualElement();
        card.AddToClassList("in-card");
        var head = new Row();
        var name = new Label(item.Title);
        name.AddToClassList("in-card-title");
        head.Add(name);
        var up = InputLook.Small("↑", () => Moved?.Invoke(index, -1));
        up.SetEnabled(index > 0);
        var down = InputLook.Small("↓", () => Moved?.Invoke(index, 1));
        down.SetEnabled(index < count - 1);
        head.Add(up);
        head.Add(down);
        head.Add(InputLook.Small("✕", () => Removed?.Invoke(index)));
        card.Add(head);
        var made = new List<ParamEditor>();
        foreach (var field in item.Fields)
        {
            var editor = ParamEditor.For(field);
            editor.Changed += value => Changed?.Invoke(index, editor.Key, value);
            made.Add(editor);
            card.Add(editor.Row);
        }
        editors.Add(made);
        return card;
    }
}
