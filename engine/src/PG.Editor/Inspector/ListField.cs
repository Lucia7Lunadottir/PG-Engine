using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Список строк с одинаковыми полями (правила раскраски земли), как список в «Свойствах» Unity:
/// у строки номер, ↑ ↓ ✕, поля — те же, что у компонентов. Значение — [{поле: значение}], правка записывает список целиком.
/// </summary>
public sealed class ListField : VisualElement
{
    private readonly SchemaField spec;
    private readonly FieldSlot slot;
    private readonly VisualElement rows = new();
    private int shown = -1;

    public ListField(string label, SchemaField spec, FieldSlot slot)
    {
        (this.spec, this.slot) = (spec, slot);
        AddToClassList("pg-event");
        style.flexDirection = FlexDirection.Column;
        Add(new Label(label));
        rows.style.flexDirection = FlexDirection.Column;
        Add(rows);
        var add = new Button(() => Write([.. Rows(), Defaults()])) { text = EditorWords.Of("list.add_row") };
        add.AddToClassList("pg-event-add");
        Add(add);
        Load();
        Bindings.Watch(this, Load);
    }

    private List<Dictionary<string, object?>> Rows()
    {
        var value = slot.Read();
        return value.ValueKind != JsonValueKind.Array ? [] :
            [.. value.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.Object)
                .Select(r => r.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone()))];
    }

    private Dictionary<string, object?> Defaults() =>
        (spec.Item ?? []).Where(f => f.Kind != "header").ToDictionary(f => f.Name, f => (object?)f.Default);

    private void Write(List<Dictionary<string, object?>> all) => slot.Write(all);

    /// <summary>Строки перестраиваются, только если их стало больше или меньше: значения поля обновляют сами.</summary>
    private void Load()
    {
        int count = Rows().Count;
        if (count == shown) return;
        shown = count;
        rows.Clear();
        for (int n = 0; n < count; n++) rows.Add(Row(n, count));
    }

    private VisualElement Row(int n, int count)
    {
        var card = new VisualElement();
        card.AddToClassList("pg-event-row");
        card.style.flexDirection = FlexDirection.Column;
        var head = new Row();
        head.AddToClassList("pg-pair");
        var number = new Label($"#{n + 1}");
        number.style.flexGrow = 1;
        head.Add(number);
        if (n > 0) head.Add(Small("↑", EditorWords.Of("list.up"), () => Swap(n, n - 1)));
        if (n < count - 1) head.Add(Small("↓", EditorWords.Of("list.down"), () => Swap(n, n + 1)));
        head.Add(Small("✕", EditorWords.Of("list.remove"), () => Write([.. Rows().Where((_, k) => k != n)])));
        card.Add(head);
        foreach (var f in spec.Item ?? [])
        {
            if (f.Kind == "header") continue;
            card.Add(FieldMakers.For(f.Kind).Make(f, Cell(n, f)));
        }
        return card;
    }

    private static Button Small(string text, string tip, Action act)
    {
        var button = new Button(act) { text = text, tooltip = tip };
        button.AddToClassList("pg-listen");
        return button;
    }

    private void Swap(int a, int b)
    {
        var all = Rows();
        (all[a], all[b]) = (all[b], all[a]);
        Write(all);
    }

    /// <summary>Ячейка «поле строки n»: читается из списка, пишется списком целиком.</summary>
    private FieldSlot Cell(int n, SchemaField f) => new(slot.Owner, slot.Component, slot.Field,
        () =>
        {
            var all = slot.Read();
            return all.ValueKind == JsonValueKind.Array && n < all.GetArrayLength() && all[n].TryGetProperty(f.Name, out var v) ? v : f.Default;
        },
        value =>
        {
            var all = Rows();
            if (n >= all.Count) return;
            all[n][f.Name] = Bridge.Plain(value);
            slot.Continue(all);                         // печатают в поле строки — одна отмена
        });
}

internal sealed class ListMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["list"];

    public VisualElement Make(SchemaField f, FieldSlot slot) => new ListField(Schema.Label(f.Name), f, slot);
}
