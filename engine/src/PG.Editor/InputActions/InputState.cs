using System.Text.Json;

namespace PG.Editor.InputActions;

/// <summary>Пункт списка выбора: значение для редактора, подпись для человека; Enabled: false — виден, но выбрать нельзя.</summary>
public sealed record Choice(string Value, string Title, bool Enabled = true);

/// <summary>
/// Поле одного параметра (Hold → Duration, Clamp → Min…). Kind: "bool", "choice", "int" или "float"; значение лежит
/// в On, Text или Number — по виду. Hint — подсказка («0 — из настроек проекта») или пусто.
/// </summary>
public sealed record InputField(string Key, string Title, string Kind, bool On, float Number, string Text, IReadOnlyList<Choice> Choices, string Hint);

/// <summary>Пункт списка Interactions или Processors: название и его параметры.</summary>
public sealed record StackItem(string Title, IReadOnlyList<InputField> Fields);

/// <summary>Список Interactions или Processors: пункты по порядку; Choices — что добавляет «＋»; Empty — надпись, когда пусто.</summary>
public sealed record InputStack(string Title, string Empty, IReadOnlyList<StackItem> Items, IReadOnlyList<Choice> Choices);

/// <summary>Назначение в дереве: подпись («Space [Клавиатура]», «WASD») и части составного (ключ, подпись).</summary>
public sealed record BindingRow(string Title, IReadOnlyList<Choice> Parts);

/// <summary>Действие в дереве. Kinds — какие назначения добавляет его «＋» (обычное, четыре кнопки, с модификатором…).</summary>
public sealed record ActionRow(string Id, string Name, IReadOnlyList<Choice> Kinds, IReadOnlyList<BindingRow> Bindings);

/// <summary>Что выбрано: действие; его назначение (Binding, −1 — само действие); часть составного (Part, пусто — всё назначение).</summary>
public readonly record struct Where(string Action, int Binding, string Part);

/// <summary>Свойства выбранного — правая колонка. Title — заголовок колонки, Section — заголовок первого раздела.</summary>
public abstract record InputProps(string Title, string Section);

/// <summary>Свойства действия: имя, Action Type, Control Type, Initial State Check, Interactions, Processors.</summary>
public sealed record ActionProps(string Title, string Section, string Name, string ActionType, IReadOnlyList<Choice> ActionTypes, string ControlType,
    IReadOnlyList<Choice> ControlTypes, bool ShowControl, bool Initial, bool ShowInitial, InputStack Interactions, InputStack Processors)
    : InputProps(Title, Section);

/// <summary>Составное назначение целиком: его вид (Type из Types) и параметры (Mode у 2D; Min, Max, Which Side Wins у оси).</summary>
public sealed record CompositeProps(string Type, IReadOnlyList<Choice> Types, IReadOnlyList<InputField> Params);

/// <summary>
/// Свойства назначения. Обычное или часть составного — Path (путь и его подпись); часть — ещё и Part из Parts;
/// составное целиком — Composite. Processors нет у части составного.
/// </summary>
public sealed record BindingProps(string Title, string Section, CompositeProps? Composite, string? Path, string PathTitle, string? Part,
    IReadOnlyList<Choice> Parts, InputStack? Processors) : InputProps(Title, Section);

/// <summary>Что показывает окно «Управление» — ответ редактора на команду input_state.</summary>
/// <param name="Maps">Наборы действий по порядку.</param>
/// <param name="Map">Открытый набор.</param>
/// <param name="Actions">Действия открытого набора с назначениями.</param>
/// <param name="Where">Что выбрано.</param>
/// <param name="Props">Свойства выбранного; null — выбирать нечего.</param>
/// <param name="Pads">Подключённые геймпады и что на них нажато — текстом.</param>
/// <param name="Listening">Редактор ждёт нажатия: оно станет путём выбранного назначения.</param>
public sealed record InputState(IReadOnlyList<string> Maps, string Map, IReadOnlyList<ActionRow> Actions, Where Where, InputProps? Props, string Pads,
    bool Listening)
{
    public static readonly InputState Empty = new([], "", [], new Where("", -1, ""), null, "", false);

    public static InputState Read(JsonElement s)
    {
        var where = s.GetProperty("where");
        var chosen = new Where(Text(where[0]), where[1].GetInt32(), Text(where[2]));
        List<string> maps = [.. s.GetProperty("maps").EnumerateArray().Select(Text)];
        List<ActionRow> actions = [.. s.GetProperty("actions").EnumerateArray().Select(Action)];
        string pads = Text(s.GetProperty("pads"));
        bool listening = s.GetProperty("listening").GetBoolean();
        return new InputState(maps, Text(s.GetProperty("map")), actions, chosen, PropsOf(s.GetProperty("props")), pads, listening);
    }

    private static string Text(JsonElement v) => v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    private static string Text(JsonElement of, string name) => Text(of.GetProperty(name));

    /// <summary>Список [значение, подпись] или [значение, подпись, можно ли выбрать].</summary>
    private static List<Choice> Choices(JsonElement list) =>
        [.. list.EnumerateArray().Select(c => new Choice(Text(c[0]), Text(c[1]), c.GetArrayLength() < 3 || c[2].GetBoolean()))];

    private static ActionRow Action(JsonElement a)
    {
        List<BindingRow> bindings = [.. a.GetProperty("bindings").EnumerateArray().Select(b => new BindingRow(Text(b, "title"), Choices(b.GetProperty("parts"))))];
        return new ActionRow(Text(a, "id"), Text(a, "name"), Choices(a.GetProperty("kinds")), bindings);
    }

    private static InputField Field(JsonElement f)
    {
        var value = f.GetProperty("value");
        bool on = value.ValueKind == JsonValueKind.True;
        float number = value.ValueKind == JsonValueKind.Number ? value.GetSingle() : 0;
        return new InputField(Text(f, "key"), Text(f, "title"), Text(f, "kind"), on, number, Text(value), Choices(f.GetProperty("choices")), Text(f, "hint"));
    }

    private static List<InputField> Fields(JsonElement list) => [.. list.EnumerateArray().Select(Field)];

    private static InputStack Stack(JsonElement s)
    {
        List<StackItem> items = [.. s.GetProperty("items").EnumerateArray().Select(i => new StackItem(Text(i, "title"), Fields(i.GetProperty("fields"))))];
        return new InputStack(Text(s, "title"), Text(s, "empty"), items, Choices(s.GetProperty("choices")));
    }

    private static InputProps? PropsOf(JsonElement p)
    {
        if (p.ValueKind != JsonValueKind.Object) return null;
        return Text(p, "kind") == "action" ? ActionOf(p) : BindingOf(p);
    }

    private static ActionProps ActionOf(JsonElement p) => new(
        Text(p, "title"), Text(p, "section"), Text(p, "name"), Text(p, "action_type"), Choices(p.GetProperty("action_types")),
        Text(p, "control_type"), Choices(p.GetProperty("control_types")), p.GetProperty("show_control").GetBoolean(),
        p.GetProperty("initial").GetBoolean(), p.GetProperty("show_initial").GetBoolean(),
        Stack(p.GetProperty("interactions")), Stack(p.GetProperty("processors")));

    private static BindingProps BindingOf(JsonElement p)
    {
        var composite = p.GetProperty("composite");
        var path = p.GetProperty("path");
        var part = p.GetProperty("part");
        var processors = p.GetProperty("processors");
        CompositeProps? whole = null;
        if (composite.ValueKind == JsonValueKind.Object)
            whole = new CompositeProps(Text(composite, "type"), Choices(composite.GetProperty("types")), Fields(composite.GetProperty("params")));
        bool hasPath = path.ValueKind == JsonValueKind.Object;
        bool hasPart = part.ValueKind == JsonValueKind.Object;
        return new BindingProps(Text(p, "title"), Text(p, "section"), whole, hasPath ? Text(path, "value") : null, hasPath ? Text(path, "title") : "",
            hasPart ? Text(part, "value") : null, hasPart ? Choices(part.GetProperty("choices")) : [],
            processors.ValueKind == JsonValueKind.Object ? Stack(processors) : null);
    }
}

/// <summary>Группа кнопок или осей устройства («Стики · X и Y»). Fits — подходит ли действию: стик для кнопки не подходит.</summary>
public sealed record ControlGroup(string Title, bool Fits, IReadOnlyList<Choice> Controls);

/// <summary>Устройство в окне «Чем вызывать действие»: клавиатура, мышь, геймпад…</summary>
public sealed record ControlDevice(string Title, IReadOnlyList<ControlGroup> Groups)
{
    /// <summary>Ответ редактора на команду input_devices.</summary>
    public static List<ControlDevice> Read(JsonElement list) => [.. list.EnumerateArray().Select(Device)];

    private static ControlDevice Device(JsonElement d) =>
        new(d.GetProperty("title").GetString() ?? "", [.. d.GetProperty("groups").EnumerateArray().Select(Group)]);

    private static ControlGroup Group(JsonElement g)
    {
        List<Choice> controls = [.. g.GetProperty("controls").EnumerateArray().Select(c => new Choice(c[0].GetString() ?? "", c[1].GetString() ?? ""))];
        return new ControlGroup(g.GetProperty("title").GetString() ?? "", g.GetProperty("fits").GetBoolean(), controls);
    }
}
