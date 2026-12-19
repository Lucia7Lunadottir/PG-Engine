using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>Делает элемент для поля компонента и связывает его с данными объекта. Новый вид поля = новый класс в <see cref="FieldMakers.All"/>.</summary>
public interface IFieldMaker
{
    /// <summary>Виды полей из описания: "float", "vec3"…</summary>
    IReadOnlyCollection<string> Kinds { get; }

    VisualElement Make(SchemaField field, FieldSlot slot);
}

internal sealed class NumberMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["float", "int"];

    public VisualElement Make(SchemaField f, FieldSlot slot)
    {
        string label = Schema.Label(f.Name);
        bool range = f.Slider && f.Min > -1e5f && f.Max < 1e5f || (f.Min, f.Max) == (0, 1);       // от 0 до 1 — с ползунком, как в старых «Свойствах»
        if (f.Kind == "int")
        {
            var whole = range ? (BaseField<int>)new SliderInt(label, (int)f.Min, (int)f.Max) { showInputField = true } : new IntegerField(label);
            whole.Bind(slot);
            return whole;
        }
        var number = range ? (BaseField<float>)new Slider(label, f.Min, f.Max) { showInputField = true } : new FloatField(label);
        if (f.Ramp.Length > 0) number.AddToClassList($"pg-ramp-{f.Ramp}");        // под ползунком — полоса цветов (температура света)
        number.Bind(slot);
        return number;
    }
}

internal sealed class SimpleMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["bool", "str", "color", "enum", "text_key"];

    public VisualElement Make(SchemaField f, FieldSlot slot)
    {
        string label = Schema.Label(f.Name);
        switch (f.Kind)
        {
            case "bool":
                var check = new Toggle(label);
                check.Bind(slot);
                return check;
            case "color":
                var color = new ColorField(label);
                color.Bind(slot);
                return color;
            case "enum":
                var list = new DropdownField(label, [.. f.Options], 0);
                list.Bind(slot);
                return list;
            default:
                var text = new TextField(label);
                text.Bind(slot);
                return text;
        }
    }
}

internal sealed class VectorMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["vec2", "vec3"];

    public VisualElement Make(SchemaField f, FieldSlot slot)
    {
        if (f.Kind == "vec2")
        {
            var two = new Vector2Field(Schema.Label(f.Name));
            two.Bind<Vector2>(slot);
            return two;
        }
        var three = new Vector3Field(Schema.Label(f.Name));
        three.Bind<Vector3>(slot);
        return three;
    }
}

internal sealed class LinkMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["entity", "file"];

    public VisualElement Make(SchemaField f, FieldSlot slot)
    {
        if (f.Kind == "entity")
        {
            var link = new ObjectField(Schema.Label(f.Name));
            link.Require(f.Options);
            link.Bind<SceneObject?>(slot);
            return link;
        }
        var file = new AssetField(Schema.Label(f.Name), [.. f.Options]);
        file.Bind(slot);
        if (!f.Options.Contains("pgmat")) return file;
        var row = new Row();                            // материал — с шариком справа
        file.style.flexGrow = 1;
        row.Add(file);
        row.Add(new MaterialBall(() => slot.Read() is { ValueKind: System.Text.Json.JsonValueKind.String } v ? v.GetString()! : ""));
        return row;
    }
}

/// <summary>
/// Выбор из того, что знает редактор: клип анимации, кость модели, группа микшера, действие «Управления»; звук — файл с кнопкой «послушать».
/// Несколько костей — список через запятую и «＋ кость».
/// </summary>
internal sealed class ChoiceMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["clip", "bone", "bones", "audio_group", "input_action", "sound", "page_element", "sprite_slice"];

    public VisualElement Make(SchemaField f, FieldSlot slot)
    {
        string label = Schema.Label(f.Name);
        if (f.Kind == "sound") return Sound(f, slot, label);
        var pairs = Choices(slot, f.Kind);
        var titles = pairs.ToDictionary(p => p.Value, p => p.Title);
        if (f.Kind != "bones")
        {
            var one = new DropdownField(label, [.. pairs.Select(p => p.Value)], -1) { formatListItemCallback = v => titles.GetValueOrDefault(v, v) };
            one.Bind(slot);
            return one;
        }
        var row = new Row();
        row.AddToClassList("pg-pair");
        var text = new TextField(label);
        text.style.flexGrow = 1;
        text.Bind(slot);
        var add = new DropdownField(null, [.. pairs.Select(p => p.Value)], -1) { formatListItemCallback = v => v.Length == 0 ? EditorWords.Of("bones.add") : v };
        add.AddToClassList("pg-add-bone");
        add.RegisterValueChangedCallback(e =>
        {
            if (e.newValue.Length == 0) return;
            var now = text.value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
            if (!now.Contains(e.newValue)) text.value = string.Join(", ", now.Append(e.newValue));
            add.SetValueWithoutNotify("");
        });
        row.Add(text);
        row.Add(add);
        return row;
    }

    private static VisualElement Sound(SchemaField f, FieldSlot slot, string label)
    {
        var row = new Row();
        row.AddToClassList("pg-pair");
        var file = new AssetField(label, [.. f.Options]);
        file.style.flexGrow = 1;
        file.Bind(slot);
        var listen = new Button(() => { if (file.value.Length > 0) Project.Listen(file.value); }) { text = "▶", tooltip = EditorWords.Of("sound.listen") };
        listen.AddToClassList("pg-listen");
        row.Add(file);
        row.Add(listen);
        return row;
    }

    /// <summary>Редактор не ответил (объект уже удалили): пустой список, а не падение окна.</summary>
    private static IReadOnlyList<(string Value, string Title)> Choices(FieldSlot slot, string kind)
    {
        try
        {
            return slot.Owner.Choices(slot.Component, slot.Field, kind);
        }
        catch (EditorException)
        {
            return [("", "")];
        }
    }
}

/// <summary>Поля, которые новые «Свойства» ещё не умеют: подсказка, где их править.</summary>
internal sealed class LaterMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => [];

    public VisualElement Make(SchemaField f, FieldSlot slot)
    {
        var note = new Label(EditorWords.Of("inspector.later", Schema.Label(f.Name)));
        note.AddToClassList("pg-later");
        return note;
    }
}

public static class FieldMakers
{
    public static readonly IFieldMaker[] All = [new NumberMaker(), new SimpleMaker(), new VectorMaker(), new LinkMaker(), new ChoiceMaker(), new EventMaker(), new ShapesMaker(), new StripMaker(), new ListMaker(), new MaterialsMaker(), new PartsMaker(), new ButtonMaker()];

    private static readonly IFieldMaker Later = new LaterMaker();

    public static IFieldMaker For(string kind) => All.FirstOrDefault(m => m.Kinds.Contains(kind)) ?? Later;

    /// <summary>
    /// Поле с подсказкой из его описания ([Tooltip] в коде компонента). Звать это, а не For(…).Make(…): иначе подсказка есть
    /// только там, где о ней вспомнили (её 15.12: «Tooltip не хватает в новых свойствах» — у материалов, настроек файлов, строк
    /// списков её не было).
    /// </summary>
    public static VisualElement Make(SchemaField field, FieldSlot slot)
    {
        var element = For(field.Kind).Make(field, slot);
        bool named = element.tooltip.Length > 0;        // у кривой и градиента title — их подпись (так их знает редактор): не затираем
        if (field.Tip.Length > 0 && !named) element.tooltip = field.Tip;
        element.Node.Set("field", field.Kind);          // редактору: это поле, у него есть меню правой кнопки
        made.AddOrUpdate(element, new Made(field, slot));
        return element;
    }

    /// <summary>Что за поле стоит за элементом: его описание и ячейка с данными.</summary>
    private sealed record Made(SchemaField Field, FieldSlot Slot);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<VisualElement, Made> made = new();

    /// <summary>
    /// Правая кнопка на поле: «Копировать», «Вставить», «Сбросить» (как было в старых «Свойствах» и «Настройках»).
    /// Само меню и перевод значения в текст для буфера обмена — у редактора (команда field_menu); здесь — что записать в ячейку.
    /// </summary>
    public static void Menu(VisualElement element)
    {
        if (!made.TryGetValue(element, out var about)) return;
        var (field, slot) = (about.Field, about.Slot);
        var described = new Dictionary<string, object?>
        {
            ["name"] = field.Name, ["kind"] = field.Kind, ["default"] = field.Default, ["min"] = field.Min, ["max"] = field.Max, ["options"] = field.Options,
        };
        System.Text.Json.JsonElement answer;
        try
        {
            answer = ExtensionHost.Current.Bridge.Call("field_menu", new() { ["field"] = described, ["value"] = slot.Read() });
        }
        catch (EditorException)
        {
            return;
        }
        if (answer.ValueKind != System.Text.Json.JsonValueKind.Object || !answer.TryGetProperty("value", out var value)) return;
        slot.Write(value.Clone());                      // «Вставить» или «Сбросить»: значение уже разобрал редактор
    }
}
