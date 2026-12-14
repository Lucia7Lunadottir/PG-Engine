using System.Numerics;
using System.Text.Json;
using PG.Editor.InputActions;
using PG.Pages;
using PG.UIElements;
using Xunit;

namespace PG.Editor.Tests;

/// <summary>
/// Окно «Управление» на C#: чтение ответа редактора, дерево действий (выбор, «＋», меню), списки Interactions и Processors,
/// формы свойств и окно «Чем вызывать действие» (поиск, выбор, «Слушать»).
/// </summary>
public sealed class InputActionsTests
{
    private sealed class Ruler : IUiMeasure
    {
        public float Advance(char letter, float size, bool bold, string font) => size / 2;

        public Vector2 Picture(string name) => default;
    }

    private static readonly Vector2 Size = new(500, 600);

    private const string Json = """
        {"maps": ["Game", "Menu"], "map": "Game", "where": ["a", 0, "up"], "pads": "🎮 Deck", "listening": true,
         "actions": [{"id": "a", "name": "Move", "kinds": [["plain", "Обычное"], ["vector", "Четыре кнопки"]],
                      "bindings": [{"title": "WASD", "parts": [["up", "Вверх: W"], ["down", "Вниз: S"]]}, {"title": "Левый стик", "parts": []}]},
                     {"id": "b", "name": "Jump", "kinds": [["plain", "Обычное"]], "bindings": []}],
         "props": {"kind": "binding", "title": "Свойства назначения", "section": "Назначение", "composite": null,
                   "path": {"value": "Key/W", "title": "W [Клавиатура]"},
                   "part": {"value": "up", "choices": [["up", "Вверх"], ["down", "Вниз"]]}, "processors": null}}
        """;

    private static JsonElement Parsed(string json) => JsonDocument.Parse(json).RootElement;

    private static InputField Number(string key, float value) => new(key, key, "float", false, value, "", [], "");

    private static InputStack Stack(params StackItem[] items) => new("Обработка", "Не добавлено", items, [new Choice("Scale", "Масштаб")]);

    /// <summary>Страница со стилями редактора и одним элементом на ней.</summary>
    private static UiDocument Opened(VisualElement element)
    {
        var page = new UiDocument(HtmlReader.Read($"<style>{EditorStyle.Css}</style>", _ => null), new Ruler());
        element.style.width = Size.X;
        element.style.height = Size.Y;
        VisualElement.Of(page.Root).Add(element);
        page.Draw(Size);
        page.Draw(Size);
        return page;
    }

    private static void Click(UiDocument page, VisualElement element)
    {
        var box = element.layout;
        var at = new Vector2(box.x + box.width / 2, box.y + box.height / 2);
        page.Mouse(at, false);
        page.Mouse(at, true);
        page.Mouse(at, false);
        page.Draw(Size);
    }

    [Fact]
    public void StateIsReadAsTheEditorSendsIt()
    {
        var state = InputState.Read(Parsed(Json));
        Assert.Equal(["Game", "Menu"], state.Maps);
        Assert.Equal(new Where("a", 0, "up"), state.Where);
        Assert.True(state.Listening);
        Assert.Equal(["Вверх: W", "Вниз: S"], state.Actions[0].Bindings[0].Parts.Select(p => p.Title));
        var binding = Assert.IsType<BindingProps>(state.Props);
        Assert.Equal(("Key/W", "W [Клавиатура]", "up"), (binding.Path, binding.PathTitle, binding.Part));
        Assert.Null(binding.Composite);
        Assert.Null(binding.Processors);                        // у части составного обработки нет
    }

    [Fact]
    public void ActionAndCompositePropsAreRead()
    {
        const string stack = """
            {"title": "Обработка", "empty": "Не добавлено", "choices": [["Scale", "Масштаб"]],
            "items": [{"title": "Зажать", "fields": [{"key": "min", "title": "Мин", "kind": "float", "value": 0.25, "choices": [], "hint": "из настроек"},
                                                      {"key": "on", "title": "Вкл", "kind": "bool", "value": true, "choices": [], "hint": ""}]}]}
            """;
        string action = """
            {"maps": [], "map": "", "actions": [], "where": ["a", -1, ""], "pads": "", "listening": false,
            "props": {"kind": "action", "title": "T", "section": "S", "name": "Move", "action_type": "Value", "action_types": [["Value", "Значение"]],
                      "control_type": "Stick", "control_types": [["Stick", "Стик", true], ["Pose", "Поза", false]], "show_control": true,
                      "initial": false, "show_initial": false, "interactions": STACK, "processors": STACK}}
            """.Replace("STACK", stack);
        var props = Assert.IsType<ActionProps>(InputState.Read(Parsed(action)).Props);
        Assert.Equal(("Move", "Value", "Stick"), (props.Name, props.ActionType, props.ControlType));
        Assert.False(props.ControlTypes[1].Enabled);            // VR: виден, но выбрать нельзя
        var field = props.Processors.Items[0].Fields[0];
        Assert.Equal(("min", "float", .25f, "из настроек"), (field.Key, field.Kind, field.Number, field.Hint));
        Assert.True(props.Processors.Items[0].Fields[1].On);
        string composite = """
            {"maps": [], "map": "", "actions": [], "where": ["a", 0, ""], "pads": "", "listening": false,
            "props": {"kind": "binding", "title": "T", "section": "S", "path": null, "part": null,
                      "composite": {"type": "vector", "types": [["vector", "Четыре кнопки"]],
                                    "params": [{"key": "mode", "title": "Режим", "kind": "choice", "value": "Analog", "choices": [["Analog", "Аналог"]], "hint": ""}]},
                      "processors": {"title": "Обработка", "empty": "", "items": [], "choices": []}}}
            """;
        var whole = Assert.IsType<BindingProps>(InputState.Read(Parsed(composite)).Props);
        Assert.Null(whole.Path);
        Assert.Equal(("vector", "Analog"), (whole.Composite!.Type, whole.Composite.Params[0].Text));
        Assert.NotNull(whole.Processors);
    }

    [Fact]
    public void TreeShowsActionsBindingsAndPartsAndTellsWhatWasClicked()
    {
        var state = InputState.Read(Parsed(Json));
        var tree = new InputTree();
        var page = Opened(tree);
        var chosen = new List<Where>();
        var asked = new List<string>();
        tree.Chosen += chosen.Add;
        tree.AddWanted += (action, _) => asked.Add($"+{action.Name}");
        tree.MenuWanted += (where, action, _) => asked.Add($"menu {action.Name} {where.Binding} {where.Part}");
        tree.Show(state.Actions, state.Where);
        page.Draw(Size);
        Assert.Equal(["Move", "WASD", "Вверх: W", "Вниз: S", "Левый стик", "Jump"], tree.Rows.Select(r => r.Text));
        Assert.Equal(new Where("a", 0, "down"), tree.Rows[3].Where);
        var rows = tree.Query<VisualElement>(className: "in-tree-row").ToList();
        Assert.True(rows[2].ClassListContains("in-on"));        // выбрана часть «Вверх»
        Click(page, rows[4].Q<Label>()!);
        Assert.Equal([new Where("a", 1, "")], chosen);
        Click(page, rows[0].Q<Button>()!);                      // «＋» у действия
        Assert.Equal(["+Move"], asked);
        var box = rows[3].layout;
        page.Context(new Vector2(box.x + 60, box.y + box.height / 2));
        Assert.Equal("menu Move 0 down", asked[^1]);
        tree.Show(state.Actions, new Where("b", -1, ""));       // выбрали другое: те же строки, другая подсветка
        Assert.Same(rows[5], tree.Query<VisualElement>(className: "in-tree-row").ToList()[5]);
        Assert.True(rows[5].ClassListContains("in-on") && !rows[2].ClassListContains("in-on"));
    }

    [Fact]
    public void StackKeepsItsFieldsWhileOnlyValuesChange()
    {
        var view = new InputStackView();
        var page = Opened(view);
        var said = new List<string>();
        view.Removed += index => said.Add($"remove {index}");
        view.Moved += (index, step) => said.Add($"move {index} {step}");
        view.AddWanted += _ => said.Add("add");
        view.Show(Stack(new StackItem("Масштаб", [Number("factor", 1)]), new StackItem("Зажать", [Number("min", 0), Number("max", 1)])));
        page.Draw(Size);
        var first = view.Editors(0)[0];
        view.Show(Stack(new StackItem("Масштаб", [Number("factor", 2.5f)]), new StackItem("Зажать", [Number("min", 0), Number("max", 1)])));
        Assert.Same(first, view.Editors(0)[0]);                 // те же поля: то, что печатают рядом, не сбито
        Assert.Equal(2.5f, first.Row.Q<FloatField>()!.value);
        var buttons = view.Query<Button>(className: "in-small").ToList();     // ＋, потом у каждого пункта: ↑ ↓ ✕
        Assert.Equal(["＋", "↑", "↓", "✕", "↑", "↓", "✕"], buttons.Select(b => b.text));
        Assert.False(buttons[1].enabledSelf);                   // первый выше не поднять
        Assert.False(buttons[5].enabledSelf);                   // последний ниже не опустить
        Click(page, buttons[2]);
        Click(page, buttons[6]);
        Click(page, buttons[0]);
        Assert.Equal(["move 0 1", "remove 1", "add"], said);
        view.Show(Stack(new StackItem("Зажать", [Number("min", 0), Number("max", 1)])));       // другой набор — строится заново
        Assert.NotSame(first, view.Editors(0)[0]);
        Assert.Equal(DisplayStyle.None, view.Q<Label>(className: "in-hint")!.style.display);
        view.Show(Stack());
        Assert.Equal(DisplayStyle.Flex, view.Q<Label>(className: "in-hint")!.style.display);   // пусто — надпись «Не добавлено»
    }

    [Fact]
    public void BindingFormShowsOnlyWhatTheBindingHas()
    {
        var form = new BindingForm();
        var page = Opened(form);
        var asked = new List<string>();
        form.Do += (name, with) => asked.Add($"{name} {string.Join(",", with.Values)}");
        bool pick = false;
        form.PickWanted += () => pick = true;
        form.Show((BindingProps)InputState.Read(Parsed(Json)).Props!);
        page.Draw(Size);
        Assert.True(form.PathShown && !form.ProcessorsShown);   // часть составного: путь и «часть», без обработки
        Assert.Equal("W [Клавиатура]  ▾", form.Path.Choose.text);
        Assert.Equal("up", form.Part.value);
        Assert.True(form.layout.y < 4 && form.Path.layout.y < 80, $"форма не прижата к верху: {form.layout.y}, {form.Path.layout.y}");
        Click(page, form.Path.Choose);
        Assert.True(pick);
        var whole = new BindingProps("T", "Составное", new CompositeProps("vector", [new Choice("vector", "Четыре кнопки")],
            [new InputField("mode", "Режим", "choice", false, 0, "Analog", [new Choice("Analog", "Аналог"), new Choice("Digital", "Цифра")], "")]),
            null, "", null, [], Stack());
        form.Show(whole);
        Assert.True(!form.PathShown && form.ProcessorsShown);
        Assert.Equal("mode", Assert.Single(form.Params).Key);
    }

    private static List<ControlDevice> Devices() =>
    [
        new("Клавиатура", [new ControlGroup("Буквы · кнопка", true, [new Choice("Key/W", "W"), new Choice("Key/L", "L")])]),
        new("Геймпад",
        [
            new ControlGroup("Стики · X и Y", false, [new Choice("Pad/LeftStick", "Левый стик")]),
            new ControlGroup("Задние кнопки · кнопка", true, [new Choice("Pad/LeftPaddle1", "Задняя левая 1 (L4)")]),
        ]),
    ];

    [Fact]
    public void PickerSearchesAndPicks()
    {
        var picker = new ControlPicker();
        var page = Opened(picker);
        var picked = new List<string>();
        picker.Picked += picked.Add;
        picker.Show(Devices(), "Pad/LeftStick");
        page.Draw(Size);
        // свёрнуто всё, кроме устройства и группы того, что выбрано сейчас
        Assert.Equal(["Клавиатура", "Геймпад", "Стики · X и Y", "Левый стик", "Задние кнопки · кнопка"], picker.Rows.Select(r => r.Text));
        picker.Search.value = "l4";
        page.Draw(Size);
        Assert.Equal(["Pad/LeftPaddle1"], picker.Rows.Where(r => r.Path.Length > 0).Select(r => r.Path));     // по названию, без учёта регистра
        picker.Search.value = "key/";
        page.Draw(Size);
        Assert.Equal(["Key/W", "Key/L"], picker.Rows.Where(r => r.Path.Length > 0).Select(r => r.Path));       // и по пути
        var row = picker.Query<VisualElement>(className: "in-pick-row").First(r => r.Q<Label>(className: "in-pick-path")?.text == "Key/L");
        Click(page, row.Q<Label>(className: "in-pick-name")!);
        Assert.Equal(["Key/L"], picked);
        picker.Search.value = "";
        page.Draw(Size);
        var keyboard = picker.Query<VisualElement>(className: "in-pick-fold").First();
        Click(page, keyboard.Q<Label>()!);                      // раскрыть устройство щелчком
        Assert.Contains("Буквы · кнопка", picker.Rows.Select(r => r.Text));
    }

    [Fact]
    public void PickerListensForTheLeftMouseButtonAndClosesByAClickAside()
    {
        var picker = new ControlPicker();
        var page = Opened(picker);
        var said = new List<string>();
        picker.Picked += path => said.Add(path);
        picker.ListenWanted += on => said.Add($"listen {on}");
        picker.Closed += () => said.Add("closed");
        picker.Show(Devices(), "");
        page.Draw(Size);
        Click(page, picker.Listen);
        Assert.Equal(["listen True"], said);                    // слушает редактор: окно только просит
        picker.Listening(true);
        page.Draw(Size);
        Click(page, picker.Listen);                             // по самой кнопке — выключить, а не «Mouse/Left»
        Assert.Equal(["listen True", "listen False"], said);
        Click(page, picker.Search);                             // где угодно ещё в окне выбора — это и есть нажатая кнопка мыши
        Assert.Equal("Mouse/Left", said[^1]);
        picker.Listening(false);
        said.Clear();
        page.Mouse(new Vector2(3, 3), true);                    // мимо окна выбора, по затемнению
        page.Mouse(new Vector2(3, 3), false);
        Assert.Equal(["closed"], said);
    }
}
