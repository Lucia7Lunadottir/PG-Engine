using System.Text.Json;
using PG.UIElements;

namespace PG.Editor.Inspector;

/// <summary>
/// Событие в «Свойствах»: список вызовов «у какого объекта — какой метод — с каким значением».
/// Значение в сцене — [{object, call, value}]; любая правка записывает список целиком, одной отменой.
/// </summary>
public sealed class EventField : VisualElement
{
    private static string Nothing => EditorWords.Of("event.nothing");
    private readonly FieldSlot slot;
    private readonly VisualElement rows = new();
    private List<Call> calls = [];
    private string shape = "";

    private sealed record Call(string Object, string Method, JsonElement Value);

    public EventField(string label, FieldSlot slot)
    {
        this.slot = slot;
        AddToClassList("pg-event");
        style.flexDirection = FlexDirection.Column;
        Add(new Label(label));
        rows.style.flexDirection = FlexDirection.Column;
        Add(rows);
        var add = new Button(() => Write([.. calls, new Call(slot.Owner.Id, "", default)])) { text = EditorWords.Of("event.add") };
        add.AddToClassList("pg-event-add");
        Add(add);
        Load();
        Bindings.Watch(this, Load);
    }

    /// <summary>Перестраиваемся, только если поменялось само устройство: иначе поле теряло бы ввод.</summary>
    private void Load()
    {
        calls = Read(slot.Read());
        var now = string.Join("|", calls.Select(c => $"{c.Object}/{c.Method}/{Raw(c.Value)}"));
        if (now == shape) return;
        shape = now;
        rows.Clear();
        for (int i = 0; i < calls.Count; i++) rows.Add(Row(i));
    }

    private static string Raw(JsonElement v) => v.ValueKind == JsonValueKind.Undefined ? "" : v.GetRawText();

    /// <summary>Испорченное событие (мусор вместо списка, число вместо объекта) читается как пустое, а не роняет окно.</summary>
    private static List<Call> Read(JsonElement value) => value.ValueKind != JsonValueKind.Array ? [] :
        [.. value.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.Object).Select(r => new Call(
            Text(r, "object"), Text(r, "call"), r.TryGetProperty("value", out var v) ? v.Clone() : default))];

    private static string Text(JsonElement row, string name) =>
        row.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private VisualElement Row(int n)
    {
        var call = calls[n];
        var card = new VisualElement();
        card.AddToClassList("pg-event-row");
        card.style.flexDirection = FlexDirection.Column;
        var top = new Row();
        top.AddToClassList("pg-pair");
        var who = new ObjectField();
        who.style.flexGrow = 1;
        var owner = call.Object.Length > 0 ? new SceneObject(call.Object) : null;
        who.SetValueWithoutNotify(owner);
        who.RegisterValueChangedCallback(e => Replace(n, new Call(e.newValue?.Id ?? "", "", default)));
        var remove = new Button(() => Write([.. calls.Where((_, k) => k != n)])) { text = "✕", tooltip = EditorWords.Of("event.remove") };
        remove.AddToClassList("pg-listen");
        top.Add(who);
        top.Add(remove);
        card.Add(top);
        var known = Methods(owner);
        var names = known.Keys.Prepend("").ToList();
        if (call.Method.Length > 0 && !known.ContainsKey(call.Method)) names.Add(call.Method);     // метод переименовали в коде: не теряем выбранное
        var bottom = new Row();
        bottom.AddToClassList("pg-pair");
        var method = new DropdownField(null, names, -1) { formatListItemCallback = m => m.Length == 0 ? Nothing : m };
        method.SetValueWithoutNotify(call.Method);
        method.style.flexGrow = 1;
        method.RegisterValueChangedCallback(e => Replace(n, call with { Method = e.newValue, Value = Start(known.GetValueOrDefault(e.newValue, "")) }));
        bottom.Add(method);
        if (Argument(known.GetValueOrDefault(call.Method, ""), call, n) is { } argument) bottom.Add(argument);
        card.Add(bottom);
        return card;
    }

    private static IReadOnlyDictionary<string, string> Methods(SceneObject? owner)
    {
        try
        {
            return Schema.CallsOf(owner?.Components ?? []);
        }
        catch (Exception e) when (e is EditorException or InvalidOperationException)
        {
            return Schema.CallsOf([]);                   // объект удалили: остались методы любого объекта
        }
    }

    /// <summary>Поле для значения, которое нужно методу; null — методу ничего не нужно.</summary>
    private VisualElement? Argument(string kind, Call call, int n)
    {
        var v = call.Value;
        VisualElement? made = kind switch
        {
            "float" => Bound(new FloatField(), v.ValueKind == JsonValueKind.Number ? v.GetSingle() : 0, x => x, n, call),
            "int" => Bound(new IntegerField(), v.ValueKind == JsonValueKind.Number ? (int)v.GetDouble() : 0, x => x, n, call),
            "bool" => Bound(new Toggle(), v.ValueKind == JsonValueKind.True, x => x, n, call),
            "str" => Bound(new TextField(), v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "", x => x, n, call),
            "entity" => Bound(new ObjectField(), v.ValueKind == JsonValueKind.String && v.GetString() is { Length: > 0 } id ? new SceneObject(id) : null, x => x?.Id ?? "", n, call),
            _ when kind.StartsWith("asset:", StringComparison.Ordinal) => Bound(new AssetField("", Schema.FilesOf(kind)), v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "", x => x, n, call),
            _ => null,
        };
        if (made is not null) made.style.flexGrow = 1;
        return made;
    }

    private VisualElement Bound<T, TOut>(BaseField<T> f, T now, Func<T, TOut> plain, int n, Call call)
    {
        f.SetValueWithoutNotify(now);
        f.RegisterValueChangedCallback(e => Replace(n, call with { Value = JsonSerializer.SerializeToElement(plain(e.newValue)) }));
        return f;
    }

    private static JsonElement Start(string kind) => JsonSerializer.SerializeToElement<object?>(kind switch
    {
        "float" => 0.0,
        "int" => 0,
        "bool" => false,
        "str" or "entity" => "",
        _ when kind.StartsWith("asset:", StringComparison.Ordinal) => "",           // ассет — путь к файлу, пусто — не выбран
        _ => null,
    });

    private void Replace(int n, Call call) => Write([.. calls.Select((c, k) => k == n ? call : c)]);

    private void Write(List<Call> all) =>
        slot.Write(all.Select(c => new Dictionary<string, object?> { ["object"] = c.Object, ["call"] = c.Method, ["value"] = c.Value.ValueKind == JsonValueKind.Undefined ? null : c.Value }).ToList());
}

internal sealed class EventMaker : IFieldMaker
{
    public IReadOnlyCollection<string> Kinds => ["event"];

    public VisualElement Make(SchemaField f, FieldSlot slot) => new EventField(Schema.Label(f.Name), slot);
}
