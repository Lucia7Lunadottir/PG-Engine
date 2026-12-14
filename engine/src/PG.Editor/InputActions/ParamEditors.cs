using PG.UIElements;

namespace PG.Editor.InputActions;

/// <summary>
/// Редактор одного параметра в свойствах «Управления»: строка «подпись — поле». Какое поле — решает вид параметра
/// (<see cref="For"/>): галочка, список или число. Changed — человек поменял значение (уже в виде, понятном редактору).
/// </summary>
public abstract class ParamEditor
{
    /// <summary>Строка с подписью и полем — её ставят в форму.</summary>
    public VisualElement Row { get; } = new Row();

    /// <summary>Ключ параметра (duration, min, mode…).</summary>
    public string Key { get; }

    public event Action<object>? Changed;

    protected ParamEditor(InputField field)
    {
        Key = field.Key;
        Row.AddToClassList("in-row");
        var caption = new Label(field.Title);
        caption.AddToClassList("in-caption");
        Row.Add(caption);
    }

    /// <summary>Показать значение, не сообщая о правке: пришло новое состояние от редактора.</summary>
    public abstract void Show(InputField field);

    protected void Say(object value) => Changed?.Invoke(value);

    /// <summary>Редактор под вид параметра.</summary>
    public static ParamEditor For(InputField field) => field.Kind switch
    {
        "bool" => new BoolEditor(field),
        "choice" => new ChoiceEditor(field),
        "int" => new IntEditor(field),
        _ => new FloatEditor(field),
    };
}

/// <summary>Да или нет.</summary>
public sealed class BoolEditor : ParamEditor
{
    private readonly Toggle box = new();

    public BoolEditor(InputField field) : base(field)
    {
        box.RegisterValueChangedCallback(e => Say(e.newValue));
        Row.Add(box);
        Show(field);
    }

    public override void Show(InputField field) => box.SetValueWithoutNotify(field.On);
}

/// <summary>Выбор из списка (Behavior у Press, Mode у 2D).</summary>
public sealed class ChoiceEditor : ParamEditor
{
    private readonly DropdownField box;

    public ChoiceEditor(InputField field) : base(field)
    {
        box = InputLook.Dropdown(field.Choices);
        box.RegisterValueChangedCallback(e => Say(e.newValue));
        Row.Add(box);
        Show(field);
    }

    public override void Show(InputField field) => box.SetValueWithoutNotify(field.Text);
}

/// <summary>Целое число (Tap Count). Правка — когда из поля ушли: Enter или щелчок мимо.</summary>
public sealed class IntEditor : ParamEditor
{
    private readonly IntegerField box = new();
    private int shown;

    public IntEditor(InputField field) : base(field)
    {
        box.RegisterCallback<FocusOutEvent>(Left);
        Row.Add(box);
        Show(field);
    }

    public override void Show(InputField field)
    {
        shown = (int)field.Number;
        box.SetValueWithoutNotify(shown);
    }

    private void Left(FocusOutEvent e)
    {
        if (e.cancelled || box.value == shown)
        {
            box.SetValueWithoutNotify(shown);
            return;
        }
        shown = box.value;
        Say(shown);
    }
}

/// <summary>Дробное число (Duration, Min, Max). Правка — когда из поля ушли: Enter или щелчок мимо.</summary>
public sealed class FloatEditor : ParamEditor
{
    private readonly FloatField box = new();
    private float shown;

    public FloatEditor(InputField field) : base(field)
    {
        box.RegisterCallback<FocusOutEvent>(Left);
        Row.Add(box);
        Show(field);
    }

    public override void Show(InputField field)
    {
        shown = field.Number;
        box.SetValueWithoutNotify(shown);
        box.tooltip = field.Hint;
    }

    private void Left(FocusOutEvent e)
    {
        if (e.cancelled || box.value == shown)
        {
            box.SetValueWithoutNotify(shown);
            return;
        }
        shown = MathF.Round(box.value, 4);
        Say(shown);
    }
}

/// <summary>Общие кусочки вида окна «Управление».</summary>
public static class InputLook
{
    /// <summary>Выпадающий список: в поле и в списке — подписи, а значение — то, что понимает редактор.</summary>
    public static DropdownField Dropdown(IReadOnlyList<Choice> choices)
    {
        var box = new DropdownField(null, [.. choices.Select(c => c.Value)], -1);
        Retitle(box, choices);
        return box;
    }

    /// <summary>Дать списку другие пункты.</summary>
    public static void Retitle(DropdownField box, IReadOnlyList<Choice> choices)
    {
        box.choices = [.. choices.Select(c => c.Value)];
        box.formatListItemCallback = value => choices.FirstOrDefault(c => c.Value == value)?.Title ?? value;
    }

    /// <summary>Строка формы: подпись слева одной колонкой, поле справа.</summary>
    public static VisualElement Line(string caption, VisualElement field)
    {
        var row = new Row();
        row.AddToClassList("in-row");
        var label = new Label(caption);
        label.AddToClassList("in-caption");
        row.Add(label);
        row.Add(field);
        return row;
    }

    /// <summary>Маленькая плоская кнопка: «＋», «✕», стрелки.</summary>
    public static Button Small(string text, Action act, string tip = "")
    {
        var button = new Button(act) { text = text, tooltip = tip };
        button.AddToClassList("in-small");
        return button;
    }
}
