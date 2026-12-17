using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>Мимика (BlendShapes): ползунок 0…1 на каждую форму модели, как веса blend shapes. Значение — {форма: вес}.</summary>
public sealed class ShapesField : VisualElement
{
    private readonly FieldSlot slot;
    private readonly Dictionary<string, Slider> sliders = [];
    // что поставила она и когда: пока документ не дошёл до этого веса, его старые ответы ползунок не двигают — иначе ползунок
    // прыгал назад и «ехал» по запоздавшим своим же записям (её 17.12)
    private readonly Dictionary<string, (float Weight, DateTime When)> mine = [];
    private bool held;

    /// <summary>Держат ползунок и не двигают столько — вес уходит в модель, не дожидаясь отпускания.</summary>
    private static readonly TimeSpan Still = TimeSpan.FromMilliseconds(250);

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
            // тянут — только ползунок; в документ (и в модель) — когда отпустили. Без мыши (стрелки, число в поле) — сразу
            slider.RegisterCallback<PointerDownEvent>(_ => held = true);
            slider.RegisterCallback<PointerUpEvent>(_ =>
            {
                held = false;
                PG.Pages.UiLater.Cancel(slider);
                Write(name, slider.value);
            });
            slider.RegisterValueChangedCallback(e =>
            {
                if (!held) Write(name, e.newValue);
                else PG.Pages.UiLater.After(slider, Still, () =>
                {
                    if (held) Write(name, slider.value);            // держит, но не двигает — применить
                });
            });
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
        if (held) return;                       // тянут: ползунок — у неё в руке
        foreach (var (name, slider) in sliders)
        {
            float stored = now.GetValueOrDefault(name);
            if (mine.TryGetValue(name, out var set))
            {
                bool arrived = MathF.Abs(stored - set.Weight) < .0001f;
                if (!arrived && DateTime.UtcNow - set.When < TimeSpan.FromSeconds(2)) continue;     // ещё в пути
                mine.Remove(name);
            }
            slider.SetValueWithoutNotify(stored);
        }
    }

    private void Write(string name, float weight)
    {
        // тянут ползунок — правки одной отменой (как у обычных чисел), а не отдельной записью на каждый шаг мыши: иначе они
        // вставали в очередь и мимика потом «плавно догоняла» ползунок (её 17.12). Тот же вес — не пишем вовсе
        var all = Read();
        float rounded = MathF.Round(weight, 2);
        if (all.TryGetValue(name, out var was) && MathF.Abs(was - rounded) < .0001f) return;
        all[name] = rounded;
        mine[name] = (rounded, DateTime.UtcNow);
        slot.Continue(all);
    }
}

internal sealed class ShapesMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["shapes"];

    public VisualElement Make(SchemaField f, FieldSlot slot) => new ShapesField(slot);
}
