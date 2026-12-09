using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>Мимика (BlendShapes): ползунок 0…1 на каждую форму модели, как веса blend shapes в Unity. Значение — {форма: вес}.</summary>
public sealed class ShapesField : VisualElement
{
    private readonly FieldSlot slot;
    private readonly Dictionary<string, Slider> sliders = [];

    public ShapesField(FieldSlot slot)
    {
        this.slot = slot;
        style.flexDirection = FlexDirection.Column;
        IReadOnlyList<(string Value, string Title)> names;
        try
        {
            names = slot.Owner.Choices(slot.Component, slot.Field);
        }
        catch (EditorException)
        {
            names = [];
        }
        if (names.Count == 0) Add(new Label("У модели нет форм (blend shapes)"));
        foreach (var (name, _) in names)
        {
            var slider = new Slider(name, 0, 1);
            slider.RegisterValueChangedCallback(e => Write(name, e.newValue));
            sliders[name] = slider;
            Add(slider);
        }
        Load();
        Bindings.Watch(this, Load);
    }

    private Dictionary<string, float> Read()
    {
        var value = slot.Read();
        return value.ValueKind != JsonValueKind.Object ? [] :
            value.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Number).ToDictionary(p => p.Name, p => p.Value.GetSingle());
    }

    private void Load()
    {
        var now = Read();
        foreach (var (name, slider) in sliders) slider.SetValueWithoutNotify(now.GetValueOrDefault(name));
    }

    private void Write(string name, float weight)
    {
        var all = Read();
        all[name] = MathF.Round(weight, 3);
        slot.Write(all);
    }
}

internal sealed class ShapesMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["shapes"];

    public VisualElement Make(SchemaField f, FieldSlot slot) => new ShapesField(slot);
}
