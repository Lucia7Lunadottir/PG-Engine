using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using PG.Editor.InputActions;
using PG.Editor.Inspector;
using PG.UIElements;

namespace PG.Editor.Animators;

/// <summary>
/// Скрипты состояния или группы (классы StateMachineBehaviour из кода проекта): карточка на каждый, в ней его поля —
/// те же, что рисуют «Свойства» (<see cref="FieldMakers"/>). «＋ Скрипт» — меню классов проекта.
/// </summary>
public sealed class StateScripts : SideForm
{
    public StateScripts(IAnimatorEdits edits, string kind, JsonObject data, AnimatorState state) : base(edits, kind, data, state)
    {
        Add(Title(EditorWords.Of("animator.scripts")));
        for (int n = 0; n < List.Count; n++) Add(Card(n));
        AddButton = new Button { text = EditorWords.Of("animator.add_script") };
        AddButton.RegisterCallback<ClickEvent>(_ => Edits.ShowMenu(Menu(), new Vector2(AddButton.layout.x, AddButton.layout.yMax)));
        Add(AddButton);
        if (Known(state).Count > 0) return;
        AddButton.SetEnabled(false);
        Add(new HelpBox(EditorWords.Of("animator.no_scripts"), HelpBoxMessageType.Info));
    }

    public Button AddButton { get; }

    private JsonArray List => Data["behaviours"]!.AsArray();

    /// <summary>Классы скриптов проекта по алфавиту.</summary>
    private static List<string> Known(AnimatorState state) =>
        state.Scripts.ValueKind == JsonValueKind.Object ? [.. state.Scripts.EnumerateObject().Select(p => p.Name).Order()] : [];

    /// <summary>Меню «＋ Скрипт»: все классы проекта.</summary>
    public PopupMenu Menu()
    {
        var menu = new PopupMenu();
        foreach (string name in Known(State)) menu.Add(name, () => Append(name));
        return menu;
    }

    private void Append(string type)
    {
        var list = List.DeepClone().AsArray();
        list.Add(new JsonObject { ["type"] = type, ["values"] = new JsonObject() });
        Set("behaviours", list);
    }

    private void Remove(int index)
    {
        var list = List.DeepClone().AsArray();
        list.RemoveAt(index);
        Set("behaviours", list);
    }

    private void Change(int index, string field, JsonNode? value, string merge)
    {
        var list = List.DeepClone().AsArray();
        var script = list[index]!.AsObject();
        if (script["values"] is not JsonObject values) script["values"] = values = new JsonObject();
        values[field] = value;
        Set("behaviours", list, merge);
    }

    /// <summary>Карточка скрипта: имя класса, «✕» и поля. Класса в проекте ещё нет — значения показаны текстом и ждут его.</summary>
    private VisualElement Card(int n)
    {
        var script = List[n]!;
        string type = Text(script["type"]);
        var card = new VisualElement();
        card.AddToClassList("sm-card");
        var head = new Row();
        var name = new Label(type);
        name.AddToClassList("sm-card-title");
        head.Add(name);
        head.Add(InputLook.Small("✕", () => Remove(n)));
        card.Add(head);
        if (!State.Scripts.TryGetProperty(type, out var fields))
        {
            foreach (var (field, value) in script["values"] as JsonObject ?? [])
                card.Add(InputLook.Line(Schema.Label(field.TrimStart('_')), new Label(value?.ToString() ?? "")));
            card.Add(new HelpBox(EditorWords.Of("animator.script_missing"), HelpBoxMessageType.Warning));
            return card;
        }
        foreach (var field in fields.EnumerateArray().Select(Schema.Parse))
            card.Add(FieldMakers.Make(field with { Name = field.Name.TrimStart('_') }, Slot(n, field)));
        return card;
    }

    /// <summary>Ячейка «поле скрипта»: читает из записи (нет значения — по умолчанию), пишет через редактор.</summary>
    private FieldSlot Slot(int n, SchemaField field)
    {
        JsonElement Read() => Fitting(List.Count > n ? List[n]!["values"]?[field.Name] : null, field);
        void Write(object? value, string merge) => Change(n, field.Name, JsonSerializer.SerializeToNode(Bridge.Plain(value ?? "")), merge);
        return new FieldSlot(new SceneObject(""), "StateScript", field.Name, Read, value => Write(value, ""))
        {
            Continue = value => Write(value, MergeOf($"script{n}{field.Name}")),
            Section = "controllers",
        };
    }

    /// <summary>Значение для поля. Unity пишет «да» и «нет» числами 1 и 0; чего нет или не того вида — значение по умолчанию.</summary>
    public static JsonElement Fitting(JsonNode? value, SchemaField field)
    {
        if (value is null) return field.Default;
        var given = JsonSerializer.SerializeToElement(value);
        if (given.ValueKind == JsonValueKind.Number && field.Kind == "bool") return JsonSerializer.SerializeToElement(given.GetDouble() > .5);
        if (given.ValueKind == JsonValueKind.Number && field.Kind == "int") return JsonSerializer.SerializeToElement((int)Math.Round(given.GetDouble()));
        bool flags = given.ValueKind is JsonValueKind.True or JsonValueKind.False && field.Default.ValueKind is JsonValueKind.True or JsonValueKind.False;
        return flags || given.ValueKind == field.Default.ValueKind ? given : field.Default;
    }

    /// <summary>От чего зависит состав карточек: какие скрипты стоят и какие классы знает проект.</summary>
    public static string Shape(JsonObject data, AnimatorState state)
    {
        var types = data["behaviours"]!.AsArray().Select(s => Text(s!["type"]));
        string known = state.Scripts.ValueKind == JsonValueKind.Object ? state.Scripts.GetRawText() : "";
        return $"{string.Join(',', types)}|{known}";
    }
}
