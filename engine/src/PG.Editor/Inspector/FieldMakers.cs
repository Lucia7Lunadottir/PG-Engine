using System.Numerics;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>Делает элемент для поля компонента и связывает его с данными объекта. Новый вид поля = новый класс в <see cref="FieldMakers.All"/>.</summary>
public interface IFieldMaker
{
    /// <summary>Виды полей из описания: "float", "vec3"…</summary>
    IReadOnlyCollection<string> Kinds { get; }

    VisualElement Make(SchemaField field, SceneObject target, string component);
}

internal sealed class NumberMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["float", "int"];

    public VisualElement Make(SchemaField f, SceneObject target, string component)
    {
        string label = Schema.Label(f.Name);
        bool range = f.Slider && f.Min > -1e5f && f.Max < 1e5f;
        if (f.Kind == "int")
        {
            var whole = range ? (BaseField<int>)new SliderInt(label, (int)f.Min, (int)f.Max) : new IntegerField(label);
            whole.BindProperty(target, component, f.Name);
            return whole;
        }
        var number = range ? (BaseField<float>)new Slider(label, f.Min, f.Max) : new FloatField(label);
        number.BindProperty(target, component, f.Name);
        return number;
    }
}

internal sealed class SimpleMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["bool", "str", "color", "enum", "text_key"];

    public VisualElement Make(SchemaField f, SceneObject target, string component)
    {
        string label = Schema.Label(f.Name);
        switch (f.Kind)
        {
            case "bool":
                var check = new Toggle(label);
                check.BindProperty(target, component, f.Name);
                return check;
            case "color":
                var color = new ColorField(label);
                color.BindProperty(target, component, f.Name);
                return color;
            case "enum":
                var list = new DropdownField(label, [.. f.Options], 0);
                list.BindProperty(target, component, f.Name);
                return list;
            default:
                var text = new TextField(label);
                text.BindProperty(target, component, f.Name);
                return text;
        }
    }
}

internal sealed class VectorMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["vec2", "vec3"];

    public VisualElement Make(SchemaField f, SceneObject target, string component)
    {
        if (f.Kind == "vec2")
        {
            var two = new Vector2Field(Schema.Label(f.Name));
            two.BindProperty<Vector2>(target, component, f.Name);
            return two;
        }
        var three = new Vector3Field(Schema.Label(f.Name));
        three.BindProperty<Vector3>(target, component, f.Name);
        return three;
    }
}

internal sealed class LinkMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["entity", "file"];

    public VisualElement Make(SchemaField f, SceneObject target, string component)
    {
        if (f.Kind == "entity")
        {
            var link = new ObjectField(Schema.Label(f.Name));
            link.BindProperty<SceneObject?>(target, component, f.Name);
            return link;
        }
        var file = new AssetField(Schema.Label(f.Name), [.. f.Options]);
        file.BindProperty(target, component, f.Name);
        return file;
    }
}

/// <summary>Поля, которые новые «Свойства» ещё не умеют: подсказка, где их править.</summary>
internal sealed class LaterMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => [];

    public VisualElement Make(SchemaField f, SceneObject target, string component)
    {
        var note = new Label($"{Schema.Label(f.Name)} — пока в старых «Свойствах»");
        note.AddToClassList("pg-later");
        return note;
    }
}

public static class FieldMakers
{
    public static readonly IFieldMaker[] All = [new NumberMaker(), new SimpleMaker(), new VectorMaker(), new LinkMaker()];

    private static readonly IFieldMaker Later = new LaterMaker();

    public static IFieldMaker For(string kind) => All.FirstOrDefault(m => m.Kinds.Contains(kind)) ?? Later;
}
