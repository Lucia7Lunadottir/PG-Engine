using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>Мимика (BlendShapes): ползунок 0…1 на каждую форму модели, как веса blend shapes. Значение — {форма: вес}.</summary>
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
        if (names.Count == 0) Add(new Label(EditorWords.Of("shapes.none")));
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
        // тянут ползунок — правки одной отменой (как у обычных чисел), а не отдельной записью на каждый шаг мыши: иначе они
        // вставали в очередь и мимика потом «плавно догоняла» ползунок (её 17.12). Тот же вес — не пишем вовсе
        var all = Read();
        float rounded = MathF.Round(weight, 2);
        if (all.TryGetValue(name, out var was) && MathF.Abs(was - rounded) < .0001f) return;
        all[name] = rounded;
        slot.Continue(all);
    }
}

internal sealed class ShapesMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["shapes"];

    public VisualElement Make(SchemaField f, FieldSlot slot) => new ShapesField(slot);
}
